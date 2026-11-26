using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using PathHistory.Contracts;
using PathHistory.Core;
using PathHistory.Windows;
using PathHistory.Storage;

namespace PathHistory.Desktop;

internal sealed partial class DesktopHost
{
    private bool CanConfigure(BrowserWindow window) => ReferenceEquals(window, main) && window.IsVisible;

    public async Task<object?> HandleAsync(BrowserWindow window, Request request)
    {
        switch (request.Command)
        {
            case "ready":
                return new { settings = history.Settings, view = window.State, monitoring = Monitoring && engine.HooksActive,
                    hotkey = hotkey.Registered, popupHotkey = popupHotkey.Registered };
            case "status":
                return new { monitoring = Monitoring && engine.HooksActive, hotkey = hotkey.Registered, popupHotkey = popupHotkey.Registered };
            case "query":
                var query = request.Get<HistoryQuery>() with { ActiveApplication = window.State.ActiveApplication };
                var querySettings = history.Settings;
                return await Task.Run(() => store.Query(query, querySettings.Ranking ?? new(), DateTimeOffset.UtcNow, querySettings.SearchCacheRows));
            case "timeline":
                var timeline = request.Get<TimelineQuery>();
                return await Task.Run(() => store.Timeline(timeline));
            case "trends":
                var horizon = request.Get<TrendRequest>().Horizon;
                return await Task.Run(() => store.Trends(horizon, DateTimeOffset.UtcNow));
            case "stats": return await Task.Run(store.Statistics);
            case "collections": return await Task.Run(store.Collections);
            case "settings" when CanConfigure(window): return await SaveSettingsAsync(request.Get<Preferences>());
            case "diagnostics" when CanConfigure(window): return history.Diagnostics();
            case "integrity" when CanConfigure(window): return await Task.Run(store.Integrity);
            case "pin":
            case "favorite":
                var flag = request.Get<SetFlag>();
                RequireId(flag.Id);
                await Task.Run(() => store.SetFlag(flag.Id, request.Command == "favorite", flag.Value));
                break;
            case "delete" when CanConfigure(window):
                var ids = request.Get<DeleteLocations>().Ids;
                if (ids is null || ids.Length is < 1 or > 1000 || ids.Any(id => id <= 0)) throw new ArgumentException("Select valid locations.");
                await Task.Run(() => store.Delete(ids));
                break;
            case "clear" when CanConfigure(window):
                if (!request.Get<Confirm>().Confirmed) throw new ArgumentException("Confirm that you want to delete the history.");
                await Task.Run(store.Clear);
                history.ClearDiagnostics();
                break;
            case "createCollection" when CanConfigure(window):
                await Task.Run(() => store.CreateCollection(request.Get<CollectionName>().Name));
                break;
            case "deleteCollection" when CanConfigure(window):
                await Task.Run(() => store.DeleteCollection(RequireId(request.Get<CollectionId>().Id)));
                break;
            case "membership" when CanConfigure(window):
                var membership = request.Get<Membership>();
                await Task.Run(() => store.SetMembership(RequireId(membership.Collection), RequireId(membership.Location), membership.Add));
                break;
            case "action":
                return await LaunchActionAsync(window, request.Get<LocationAction>());
            case "closeLauncher" when ReferenceEquals(window, launcher):
                launcher.Hide();
                return true;
            case "export" when CanConfigure(window):
                return await ExportAsync(window, request.Get<Transfer>().Format);
            case "import" when CanConfigure(window):
                return await ImportAsync(window, request.Get<Transfer>().Format);
            default: throw new ArgumentException("Unknown command for this window.");
        }
        Broadcast("changed");
        return true;
    }

    private static long RequireId(long id) => id > 0 ? id : throw new ArgumentException("Invalid location or collection.");

    private async Task<string> LaunchActionAsync(BrowserWindow window, LocationAction request)
    {
        var isLauncher = ReferenceEquals(window, launcher);
        var expected = target;
        var gesture = window.State.Activation;
        var entry = await Task.Run(() => store.Find(RequireId(request.Id))) ?? throw new ArgumentException("This location was removed.");
        if (!window.IsVisible || isLauncher && window.State.Activation != gesture) throw new ArgumentException("The launcher context changed.");
        var operation = request.Action;
        if (operation == "default")
            operation = history.Settings.LauncherAction switch
            {
                LauncherAction.Copy => "copy",
                LauncherAction.Open => "open",
                _ when isLauncher && window.State.HasDialog => "navigate",
                _ when isLauncher && window.State.Popup && expected.IsLive && history.Settings.Clipboard != ClipboardMode.Disabled => "paste",
                _ => "open"
            };
        if (operation == "paste")
        {
            if (!isLauncher || !expected.IsLive) throw new ArgumentException("Open the history popup from the window to paste into.");
            Copy(entry.Path);
            window.Hide();
            if (await Task.Run(() => TargetInput.Paste(expected))) return "Pasted.";
            // The popup is hidden, so report the fallback where the user can see it.
            tray.ShowBalloonTip(2500, "PathHistory", "Copied the path. Press Ctrl+V to paste it.", System.Windows.Forms.ToolTipIcon.Info);
            return "Copied to clipboard.";
        }
        if (operation is "copy" or "copyParent" or "copyName")
        {
            Copy(operation switch { "copyParent" when entry.Kind == LocationKind.File => entry.Parent ?? entry.Path,
                "copyName" => entry.Name, _ => entry.Path });
            if (isLauncher) window.Hide();
            return "Copied to clipboard.";
        }
        if (operation is "navigate" or "insert")
        {
            if (!isLauncher || !expected.IsDialogWindow) throw new ArgumentException("Open the launcher from a Windows file dialog.");
            var directory = entry.Kind == LocationKind.Directory ? entry.Path : entry.Parent ?? entry.Path;
            window.Hide();
            var success = operation == "insert"
                ? await engine.InsertAsync(expected, entry.Path)
                : await engine.NavigateAsync(expected, directory);
            if (success) return operation == "insert" ? "Path inserted." : "Dialog navigation verified.";
            var notice = history.Settings.Clipboard != ClipboardMode.Disabled
                ? "Windows could not verify the dialog update. Use Copy full path or Copy parent directory to paste it manually."
                : "Windows could not verify the dialog update.";
            if (window.State.Activation == gesture)
            {
                window.Present(window.State);
                window.Post("notice", notice);
            }
            return notice;
        }
        if (operation == "check") return await CheckAvailabilityAsync(entry);
        if (operation is not ("open" or "parent" or "select")) throw new ArgumentException("Action is unavailable.");
        if (!shellGate.Wait(0)) throw new InvalidOperationException("Windows is still opening another location.");
        var task = Task.Run(() =>
        {
            try { ShellPaths.Open(entry, operation); }
            finally { shellGate.Release(); }
        });
        await task.WaitAsync(TimeSpan.FromSeconds(8));
        if (isLauncher) window.Hide();
        return "Opened.";
    }

    private async Task<string> CheckAvailabilityAsync(HistoryEntry entry)
    {
        if (!WindowsPath.TryParse(entry.Path, out var path)) throw new ArgumentException("This path is invalid.");
        if (!shellGate.Wait(0)) throw new InvalidOperationException("Windows is still checking another location.");
        var work = Task.Run(() =>
        {
            try
            {
                var status = ShellPaths.Check(path, entry.Kind);
                store.SetAvailability(path.Display, entry.Kind, status, DateTimeOffset.UtcNow);
                return status;
            }
            finally { shellGate.Release(); }
        });
        var status = await work.WaitAsync(TimeSpan.FromSeconds(5));
        Broadcast("changed");
        return status switch { Availability.Exists => "Location is available.", Availability.Missing => "Location was not found.",
            _ => "Windows could not verify this location." };
    }

    private void AutoCopy(string value) => app.Dispatcher.BeginInvoke(() =>
    {
        if (!Monitoring || history.Settings.Clipboard is not (ClipboardMode.File or ClipboardMode.Parent)) return;
        try { Copy(value); }
        catch (System.Runtime.InteropServices.COMException) { history.ReportFault("Clipboard busy"); }
    });

    private void Copy(string value)
    {
        if (history.Settings.Clipboard == ClipboardMode.Disabled) throw new ArgumentException("Clipboard integration is disabled.");
        Clipboard.SetText(value);
    }

    private async Task<string?> ExportAsync(BrowserWindow window, string format)
    {
        var extension = format switch { "json" or "diagnostics" => "json", "csv" => "csv", "backup" => "db",
            _ => throw new ArgumentException("Unsupported export type.") };
        var dialog = new SaveFileDialog
        {
            FileName = format == "diagnostics" ? "PathHistory-diagnostics" : "PathHistory-history",
            DefaultExt = extension, Filter = $"{extension.ToUpperInvariant()} files|*.{extension}", AddExtension = true
        };
        if (dialog.ShowDialog(window) != true) return null;
        var destination = dialog.FileName;
        EnsureExternal(destination);
        await Task.Run(async () =>
        {
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (format == "backup") store.Backup(temporary);
                else if (format == "csv")
                {
                    var events = store.Export().Events;
                    await using var writer = new StreamWriter(temporary, false, new UTF8Encoding(true));
                    await writer.WriteLineAsync("Path,Kind,Application,Operation,Time,Confidence");
                    foreach (var row in events)
                        await writer.WriteLineAsync(string.Join(',', Csv(row.Path), Csv(row.Kind.ToString()), Csv(row.Application),
                            Csv(row.Operation), Csv(row.At.ToString("O")), row.Confidence.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                }
                else
                {
                    await using var stream = File.Create(temporary);
                    if (format == "diagnostics") await JsonSerializer.SerializeAsync(stream, history.Diagnostics(), Request.Json);
                    else await JsonSerializer.SerializeAsync(stream, store.Export(), Request.Json);
                }
                File.Move(temporary, destination, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        });
        return "Export saved.";
    }

    private void EnsureExternal(string path)
    {
        if (WindowsPath.TryParse(Path.GetFullPath(path), out var where)
            && WindowsPath.TryParse(Path.GetFullPath(home), out var root) && where.IsWithin(root))
            throw new ArgumentException("Choose a location outside the PathHistory data directory.");
    }

    private async Task<string?> ImportAsync(BrowserWindow window, string format)
    {
        if (format is not ("json" or "backup")) throw new ArgumentException("Unsupported import type.");
        var dialog = new OpenFileDialog { Filter = format == "json" ? "PathHistory JSON|*.json" : "PathHistory backup|*.db" };
        if (dialog.ShowDialog(window) != true) return null;
        var count = await Task.Run(async () =>
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > 96 * 1024 * 1024) throw new ArgumentException("The selected history file exceeds 96 MB.");
            HistoryArchive archive;
            if (format == "backup") archive = HistoryStore.ReadBackup(info.FullName);
            else
            {
                await using var stream = info.OpenRead();
                archive = await JsonSerializer.DeserializeAsync<HistoryArchive>(stream, Request.Json)
                    ?? throw new ArgumentException("The history archive is empty.");
            }
            return store.Import(archive, history.Settings);
        });
        Broadcast("changed");
        return $"Imported {count} usage events.";
    }

    private static string Csv(string? text)
    {
        var cell = text ?? "";
        var first = cell.AsSpan().TrimStart();
        if (!first.IsEmpty && first[0] is '=' or '+' or '-' or '@') cell = "'" + cell;
        return "\"" + cell.Replace("\"", "\"\"") + "\"";
    }
}
