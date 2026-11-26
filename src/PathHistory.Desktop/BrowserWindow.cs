using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using PathHistory.Contracts;

namespace PathHistory.Desktop;

internal sealed class BrowserWindow : Window
{
    private const string Host = "pathhistory.local";
    private const string Page = "https://" + Host + "/index.html";
    private readonly DesktopHost desktop;
    private readonly bool launcher;
    private readonly TextBlock status = new();
    private readonly WebView2 browser = new();
    private readonly Grid layout = new();
    private readonly HashSet<string> pending = [];
    private bool ready;
    private bool starting;
    private bool closed;
    public ViewState State { get; private set; }

    public BrowserWindow(DesktopHost desktop, bool launcher)
    {
        this.desktop = desktop;
        this.launcher = launcher;
        State = new(launcher ? "launcher" : "main", null, null, false, 0);
        Title = launcher ? "PathHistory Quick Launcher" : "PathHistory";
        Width = launcher ? 700 : 1180;
        Height = launcher ? 485 : 790;
        MinWidth = launcher ? 350 : 660;
        MinHeight = launcher ? 240 : 480;
        WindowStartupLocation = launcher ? WindowStartupLocation.Manual : WindowStartupLocation.CenterScreen;
        if (launcher)
        {
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            ShowInTaskbar = false;
            Topmost = true;
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Hide(); e.Handled = true; } };
            Deactivated += (_, _) => { if (IsVisible) Hide(); };
        }
        status.Margin = new Thickness(24);
        status.Text = "Starting PathHistory…";
        status.TextWrapping = TextWrapping.Wrap;
        layout.Children.Add(status);
        browser.Visibility = Visibility.Hidden;
        browser.AllowExternalDrop = false;
        layout.Children.Add(browser);
        Content = layout;
        Closed += (_, _) => { closed = true; browser.Dispose(); };
    }

    public void Present(ViewState state)
    {
        State = state;
        if (launcher) desktop.PositionLauncher(this);
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        if (ready)
        {
            Post("view", state);
            if (launcher) browser.Focus();
        }
        else if (!starting) _ = InitializeAsync();
    }

    public void Post(string name, object? value = null)
    {
        if (closed || !ready || browser.CoreWebView2?.Source != Page) return;
        browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new HostEvent(Request.Current, name, value), Request.Json));
    }

    private async Task InitializeAsync()
    {
        starting = true;
        try
        {
            var assets = Path.Combine(AppContext.BaseDirectory, "ui");
            if (!File.Exists(Path.Combine(assets, "index.html"))) throw new FileNotFoundException("Packaged interface assets are missing.");
            var environment = await desktop.EnvironmentAsync();
            if (closed) return;
            await browser.EnsureCoreWebView2Async(environment);
            if (closed) return;
            var core = browser.CoreWebView2;
            core.SetVirtualHostNameToFolderMapping(Host, assets, CoreWebView2HostResourceAccessKind.Deny);
            core.Settings.AreHostObjectsAllowed = false;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.AreDefaultScriptDialogsEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.NavigationStarting += (_, e) => e.Cancel = e.Uri != Page;
            core.FrameNavigationStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.WebMessageReceived += Receive;
            core.NavigationCompleted += (_, e) =>
            {
                if (!e.IsSuccess) status.Text = "The packaged interface could not be loaded.";
                else
                {
                    status.Visibility = Visibility.Collapsed;
                    browser.Visibility = Visibility.Visible;
                    if (launcher && IsVisible) browser.Focus();
                }
            };
            core.ProcessFailed += (_, _) =>
            {
                ready = false;
                browser.Visibility = Visibility.Hidden;
                status.Visibility = Visibility.Visible;
                status.Text = "The interface process stopped. Exit PathHistory from the tray and reopen it.";
            };
            core.Navigate(Page);
        }
        catch (Exception ex)
        {
            if (!closed)
                status.Text = ex is WebView2RuntimeNotFoundException
                    ? "Install Microsoft Edge WebView2 Runtime and reopen PathHistory."
                    : "PathHistory could not load its interface. " + ex.GetType().Name;
        }
    }

    private async void Receive(object? sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (closed || args.Source != Page || browser.CoreWebView2.Source != Page) return;
        Request request;
        try { request = Request.Parse(args.WebMessageAsJson); }
        catch (Exception ex) when (ex is ArgumentException or JsonException) { return; }
        if (pending.Count >= 32) { Reply(new(Request.Current, request.Id, false, null, "PathHistory is busy. Try again.")); return; }
        if (!pending.Add(request.Id)) return;
        try
        {
            if (request.Command == "ready") ready = true;
            var result = await desktop.HandleAsync(this, request);
            Reply(new(Request.Current, request.Id, true, result, null));
        }
        catch (Exception ex)
        {
            var message = ex is ArgumentException or InvalidOperationException ? ex.Message : $"The operation failed ({ex.GetType().Name}).";
            Reply(new(Request.Current, request.Id, false, null, message));
        }
        finally { pending.Remove(request.Id); }
    }

    private void Reply(Response response)
    {
        if (!closed && browser.CoreWebView2?.Source == Page)
            browser.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(response, Request.Json));
    }
}
