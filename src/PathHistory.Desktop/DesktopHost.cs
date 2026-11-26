using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using PathHistory.Application;
using PathHistory.Contracts;
using PathHistory.Core;
using PathHistory.Storage;
using PathHistory.Windows;
using Forms = System.Windows.Forms;

namespace PathHistory.Desktop;

internal sealed partial class DesktopHost : IDisposable
{
    private readonly System.Windows.Application app;
    private readonly HistoryService history;
    private readonly HistoryStore store;
    private readonly string home;
    private readonly Hotkey hotkey = new();
    private readonly Hotkey popupHotkey = new();
    private readonly DialogEngine engine = new();
    private readonly Forms.NotifyIcon tray;
    private readonly Forms.ToolStripMenuItem pause;
    private readonly Icon icon;
    private readonly DispatcherTimer refresh;
    private readonly DispatcherTimer retention;
    private readonly DispatcherTimer launcherIdle;
    private readonly SemaphoreSlim settingsGate = new(1);
    private readonly SemaphoreSlim shellGate = new(2);
    private Task<CoreWebView2Environment>? environment;
    private BrowserWindow? main;
    private BrowserWindow? launcher;
    private long activation;
    private WindowTarget target;
    private (int X, int Y)? anchor;

    public DesktopHost(System.Windows.Application app, HistoryService history, HistoryStore store, string home)
    {
        this.app = app;
        this.history = history;
        this.store = store;
        this.home = home;
        engine.Observation += history.Observe;
        engine.Fault += history.ReportFault;
        engine.ApplicationAllowed = (name, executable) => history.Settings.AllowsApplication(name, executable);
        engine.Enabled = Monitoring;
        hotkey.Pressed += () => _ = ShowLauncherAsync();
        popupHotkey.Pressed += () => _ = ShowLauncherAsync(popup: true);
        if (!hotkey.Set(history.Settings.Shortcut)) history.ReportFault("Global shortcut unavailable");
        if (!popupHotkey.Set(history.Settings.PopupShortcut)) history.ReportFault("History popup shortcut unavailable");
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open PathHistory", null, (_, _) => ShowMain());
        menu.Items.Add("Open quick launcher", null, (_, _) => _ = ShowLauncherAsync());
        menu.Items.Add("Show recent paths", null, (_, _) => _ = ShowLauncherAsync(popup: true));
        pause = new Forms.ToolStripMenuItem("", null, async (_, _) =>
        {
            try { await SaveSettingsAsync(history.Settings with { Monitoring = !history.Settings.Monitoring, PrivateMode = false }); }
            catch (Exception ex) { ShowError(ex); }
        });
        menu.Items.Add(pause);
        menu.Items.Add("Settings", null, (_, _) => ShowMain("settings"));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => app.Shutdown());
        icon = DrawIcon();
        tray = new Forms.NotifyIcon { Icon = icon, ContextMenuStrip = menu, Visible = true };
        tray.DoubleClick += (_, _) => ShowMain();
        RefreshTray();
        refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(140), DispatcherPriority.Background, (_, _) =>
        {
            Broadcast("changed");
        }, app.Dispatcher);
        refresh.Stop();
        retention = new DispatcherTimer(TimeSpan.FromHours(12), DispatcherPriority.Background, async (_, _) =>
        {
            try { await Task.Run(() => store.Purge(history.Settings, DateTimeOffset.UtcNow)); }
            catch (Exception ex) { history.ReportFault(ex.GetType().Name); }
        }, app.Dispatcher);
        launcherIdle = new DispatcherTimer(TimeSpan.FromMinutes(2), DispatcherPriority.Background, (_, _) => UnloadLauncher(), app.Dispatcher);
        launcherIdle.Stop();
        history.Changed += ScheduleRefresh;
        history.CopyRequested += AutoCopy;
    }

    private bool Monitoring => history.Settings.Monitoring && !history.Settings.PrivateMode;

    public Task<CoreWebView2Environment> EnvironmentAsync() =>
        environment ??= CoreWebView2Environment.CreateAsync(null, Path.Combine(home, "WebView2"),
            new CoreWebView2EnvironmentOptions { EnableTrackingPrevention = true });

    public void ShowMain(string? page = null)
    {
        if (main is null)
        {
            main = new(this, false) { Icon = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,
                Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()) };
            main.Closed += (_, _) =>
            {
                main = null;
                if (launcher?.IsVisible != true) store.ReleaseSearchCache();
                if (!history.Settings.CloseToTray && !app.Dispatcher.HasShutdownStarted) app.Shutdown();
            };
        }
        main.Present(new("main", page, null, false, ++activation));
    }

    // The popup is the Win+V style history list: compact, recent first, next to the caret, and Enter pastes.
    private async Task ShowLauncherAsync(bool popup = false)
    {
        var visible = launcher?.IsVisible == true;
        if (visible && launcher!.State.Popup == popup) { launcher.Hide(); return; }
        if (!visible)
        {
            // Switching between launcher and popup keeps the window the user started from.
            target = WindowTarget.Foreground;
            if (target.ProcessId == Environment.ProcessId) target = default;
            anchor = TargetInput.Caret(target);
        }
        var current = ++activation;
        var remembered = target;
        var application = GetProcessName(remembered.ProcessId);
        if (launcher is null)
        {
            launcher = new(this, true);
            launcher.IsVisibleChanged += (_, _) =>
            {
                launcherIdle.Stop();
                if (launcher?.IsVisible == false) launcherIdle.Start();
            };
        }
        launcher.Present(new("launcher", null, application, remembered.IsDialogWindow, current, popup));
        if (remembered.IsDialogWindow && !await engine.IsDialogAsync(remembered) && launcher.State.Activation == current)
            launcher.Post("notice", "This dialog may require pasting the path manually.");
    }

    private static string? GetProcessName(uint id)
    {
        if (id == 0) return null;
        try { using var process = Process.GetProcessById((int)id); return process.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { return null; }
    }

    public void PositionLauncher(BrowserWindow window)
    {
        var cursor = Forms.Cursor.Position;
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        if (window.State.Popup)
        {
            var point = anchor is { } caret ? new System.Drawing.Point(caret.X, caret.Y) : cursor;
            var area = Forms.Screen.FromPoint(point).WorkingArea;
            SetWindowPos(hwnd, 0, point.X, point.Y, 0, 0, 0x0015);
            var scale = Math.Max(96, GetDpiForWindow(hwnd)) / 96.0;
            int popupWidth = Math.Min((int)(460 * scale), area.Width - 24), popupHeight = Math.Min((int)(540 * scale), area.Height - 24);
            var gap = (int)(8 * scale);
            var x = Math.Clamp(point.X - (int)(20 * scale), area.Left + 12, area.Right - popupWidth - 12);
            // Below the caret like Win+V, or above it when the caret is near the bottom of the screen.
            var y = point.Y + gap + popupHeight <= area.Bottom - 12 ? point.Y + gap : Math.Max(area.Top + 12, point.Y - popupHeight - gap * 3);
            SetWindowPos(hwnd, 0, x, y, popupWidth, popupHeight, 0x0014);
            return;
        }
        var monitor = (target.IsLive ? Forms.Screen.FromHandle(target.Handle) : Forms.Screen.FromPoint(cursor)).WorkingArea;
        SetWindowPos(hwnd, 0, cursor.X, cursor.Y, 0, 0, 0x0015);
        var dpi = Math.Max(96, GetDpiForWindow(hwnd)) / 96.0;
        var width = Math.Min((int)(700 * dpi), monitor.Width - 24);
        var height = Math.Min((int)(485 * dpi), monitor.Height - 24);
        SetWindowPos(hwnd, 0, monitor.Left + (monitor.Width - width) / 2, monitor.Top + (monitor.Height - height) / 3,
            width, height, 0x0014);
    }

    private void UnloadLauncher()
    {
        var previous = launcher;
        launcher = null;
        previous?.Close();
        launcherIdle.Stop();
        if (main is null) store.ReleaseSearchCache();
    }

    private void RefreshTray()
    {
        var status = history.Settings.PrivateMode ? "Private mode" : Monitoring && engine.HooksActive ? "Monitoring" : "Paused";
        tray.Text = "PathHistory · " + status;
        pause.Text = Monitoring ? "Pause monitoring" : "Resume monitoring";
    }

    private void ScheduleRefresh() => app.Dispatcher.BeginInvoke(() =>
    {
        if (!refresh.IsEnabled) refresh.Start();
    });

    private void Broadcast(string name, object? value = null)
    {
        if (name == "changed") refresh.Stop();
        main?.Post(name, value);
        launcher?.Post(name, value);
    }

    private async Task<Preferences> SaveSettingsAsync(Preferences value)
    {
        await settingsGate.WaitAsync();
        var previous = history.Settings;
        try
        {
            value = value.Validate();
            if (!hotkey.Set(value.Shortcut)) throw new ArgumentException("Windows could not register that shortcut. Choose another combination.");
            if (!popupHotkey.Set(value.PopupShortcut))
                throw new ArgumentException("Windows could not register the history popup shortcut. Choose another combination.");
            if (value.Startup != previous.Startup) ConfigureStartup(value.Startup);
            var saved = await history.SaveSettingsAsync(value);
            engine.Enabled = Monitoring;
            if (saved.PrivateMode) history.ClearDiagnostics();
            RefreshTray();
            Broadcast("settings", saved);
            return saved;
        }
        catch
        {
            if (value.Shortcut != previous.Shortcut) hotkey.Set(previous.Shortcut);
            if (value.PopupShortcut != previous.PopupShortcut) popupHotkey.Set(previous.PopupShortcut);
            if (value.Startup != previous.Startup) ConfigureStartup(previous.Startup);
            throw;
        }
        finally { settingsGate.Release(); }
    }

    internal static void ConfigureStartup(bool value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (value) key.SetValue("PathHistory", "\"" + Environment.ProcessPath + "\" --background");
        else key.DeleteValue("PathHistory", false);
    }

    private void ShowError(Exception ex) => tray.ShowBalloonTip(2000, "PathHistory",
        ex is ArgumentException ? ex.Message : "The settings could not be saved.", Forms.ToolTipIcon.Warning);

    private static Icon DrawIcon()
    {
        using var image = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(image);
        graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var blue = new SolidBrush(Color.FromArgb(19, 76, 175));
        using var white = new Pen(Color.White, 2.3f) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round };
        graphics.FillEllipse(blue, 1, 1, 30, 30);
        graphics.DrawLines(white, [new System.Drawing.Point(8, 20), new System.Drawing.Point(8, 12), new System.Drawing.Point(14, 12), new System.Drawing.Point(16, 15), new System.Drawing.Point(24, 15), new System.Drawing.Point(24, 22), new System.Drawing.Point(13, 22)]);
        var handle = image.GetHicon();
        try { using var original = Icon.FromHandle(handle); return (Icon)original.Clone(); }
        finally { DestroyIcon(handle); }
    }

    public void Dispose()
    {
        refresh.Stop();
        retention.Stop();
        history.Changed -= ScheduleRefresh;
        history.CopyRequested -= AutoCopy;
        tray.Visible = false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();
        icon.Dispose();
        UnloadLauncher();
        main?.Close();
        hotkey.Dispose();
        popupHotkey.Dispose();
        engine.Dispose();
    }

    [DllImport("user32")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32")] private static extern bool DestroyIcon(nint icon);
}
