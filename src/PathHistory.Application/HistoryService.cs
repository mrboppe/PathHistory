using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using PathHistory.Core;
using PathHistory.Storage;
using PathHistory.Windows;

namespace PathHistory.Application;

public sealed record Diagnostic(DateTimeOffset At, string Application, uint ProcessId, string Dialog, string Outcome,
    string Method, double Confidence, string Adapter, string[] Properties, double DurationMs, string? Error);
public sealed class HistoryService : IDisposable
{
    private readonly HistoryStore store;
    private readonly ILogger<HistoryService> logger;
    private readonly ConcurrentQueue<Diagnostic> diagnostics = new();
    private readonly Channel<DialogObservation> pending = Channel.CreateBounded<DialogObservation>(new BoundedChannelOptions(128)
        { SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest });
    private readonly CancellationTokenSource lifetime = new();
    private readonly object writeGate = new();
    private int checking;
    private Preferences preferences;
    public Preferences Settings => Volatile.Read(ref preferences);
    public event Action? Changed;
    public event Action<string>? CopyRequested;

    public HistoryService(HistoryStore store, ILogger<HistoryService> logger)
    {
        this.store = store;
        this.logger = logger;
        store.Initialize();
        preferences = store.ReadSettings();
        store.Purge(preferences, DateTimeOffset.UtcNow);
        _ = ConsumeAsync();
    }

    public Task<Preferences> SaveSettingsAsync(Preferences value) => Task.Run(() =>
    {
        lock (writeGate)
        {
            var saved = store.SaveSettings(value);
            Volatile.Write(ref preferences, saved);
            return saved;
        }
    });

    public void Observe(DialogObservation observed)
    {
        var settings = Settings;
        if (!settings.Monitoring || settings.PrivateMode || !settings.AllowsApplication(observed.Application, observed.Executable)) return;
        if (observed.Paths.Any(path => WindowsPath.TryParse(path, out var parsed) && !settings.AllowsPath(parsed))) return;
        AddDiagnostic(new(observed.Timestamp, observed.Application, observed.Target.ProcessId, observed.Kind.ToString(),
            observed.Outcome.ToString(), observed.Method, observed.Confidence, observed.Adapter, observed.Properties, observed.DurationMs, observed.Error));
        if (observed.Outcome == DialogOutcome.Confirmed && observed.Confidence >= settings.MinimumConfidence)
            pending.Writer.TryWrite(observed);
    }

    public void ReportFault(string code) => AddDiagnostic(new(DateTimeOffset.UtcNow, "", 0, "", "Error", "Windows UI Automation", 0, "", [], 0, code));

    private void AddDiagnostic(Diagnostic row)
    {
        var settings = Settings;
        if (settings.PrivateMode) return;
        diagnostics.Enqueue(row);
        while (diagnostics.Count > settings.DiagnosticLimit) diagnostics.TryDequeue(out _);
        if (settings.DiagnosticLogging)
            logger.LogInformation("Dialog {Dialog} {Outcome} in process {ProcessId} using {Adapter} at confidence {Confidence}. Error code {Error}",
                row.Dialog, row.Outcome, row.ProcessId, row.Adapter, row.Confidence, row.Error);
        Changed?.Invoke();
    }

    public Diagnostic[] Diagnostics() => diagnostics.Reverse().ToArray();
    public void ClearDiagnostics() => diagnostics.Clear();

    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var observation in pending.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                try { Record(observation); }
                catch (Exception ex) { ReportFault(ex.GetType().Name); }
            }
        }
        catch (OperationCanceledException) { }
    }

    private void Record(DialogObservation observation)
    {
        var settings = Settings;
        if (!settings.Monitoring || settings.PrivateMode || !settings.AllowsApplication(observation.Application, observation.Executable)) return;
        var events = new List<Usage>();
        foreach (var value in observation.Paths)
        {
            if (!WindowsPath.TryParse(value, out var path) || !settings.AllowsPath(path)) continue;
            var network = ShellPaths.NetworkStatus(path);
            // Dialogs with custom accept labels, such as a CAD "New" dialog, are classified as Unknown. Their
            // candidates come from the filename field, so they are files unless a local check shows a folder.
            var kind = observation.Kind == DialogKind.Folder
                || observation.Kind == DialogKind.Unknown && network == false && Directory.Exists(path.Display)
                ? LocationKind.Directory : LocationKind.File;
            if (!settings.IncludeNetwork && network != false) continue;
            if (network == true && settings.ResolveMappedDrives && ShellPaths.ResolveMapped(path) is { } mapped)
            {
                if (!settings.AllowsPath(mapped)) continue;
                path = mapped;
            }
            events.Add(new(Guid.NewGuid(), path.Display, kind, observation.Application, observation.Executable,
                (int)observation.Target.ProcessId, observation.Title, observation.Kind.ToString(), observation.Timestamp,
                observation.Method, observation.Confidence, Network: network));
        }
        if (events.Count == 0) return;
        lock (writeGate)
        {
            settings = Settings;
            if (!settings.Monitoring || settings.PrivateMode || store.Record(events, settings, DateTimeOffset.UtcNow) == 0) return;
        }
        Changed?.Invoke();
        if (events.Count == 1 && events[0].Network == false) CheckLocal(events[0]);
        if (events.Count != 1 || !Settings.Monitoring || Settings.PrivateMode) return;
        var first = events[0];
        if (settings.Clipboard == ClipboardMode.File && first.Kind == LocationKind.File) CopyRequested?.Invoke(first.Path);
        if (settings.Clipboard == ClipboardMode.Parent && WindowsPath.TryParse(first.Path, out var location))
            CopyRequested?.Invoke(first.Kind == LocationKind.Directory ? first.Path : location.Parent ?? first.Path);
    }

    private void CheckLocal(Usage usage)
    {
        if (Interlocked.CompareExchange(ref checking, 1, 0) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                if (!WindowsPath.TryParse(usage.Path, out var path) || Settings.PrivateMode) return;
                var available = ShellPaths.Check(path, usage.Kind);
                if (available == Availability.Unknown) return;
                lock (writeGate)
                {
                    if (!Settings.Monitoring || Settings.PrivateMode || !Settings.AllowsPath(path)) return;
                    store.SetAvailability(path.Display, usage.Kind, available, DateTimeOffset.UtcNow);
                }
                Changed?.Invoke();
            }
            catch (Exception ex) { ReportFault(ex.GetType().Name); }
            finally { Volatile.Write(ref checking, 0); }
        });
    }

    public void Dispose()
    {
        pending.Writer.TryComplete();
        lifetime.Cancel();
        lifetime.Dispose();
    }
}
