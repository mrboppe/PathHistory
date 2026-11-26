using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows.Automation;
using PathHistory.Core;

namespace PathHistory.Windows;

// One background MTA owns every UIA subscription. WinEvent callbacks never call UIA.
public sealed class DialogEngine : IDisposable
{
    private readonly BlockingCollection<Action> queue = new(256);
    private readonly ConcurrentDictionary<nint, Session> sessions = new();
    private readonly ConcurrentDictionary<nint, (Session Session, bool Confirm)> buttons = new();
    private readonly List<nint> hooks = [];
    private readonly IDialogAdapter[] adapters;
    private readonly Native.WinEvent callback;
    private volatile bool enabled = true;
    private volatile bool disposed;
    private int generation;
    public event Action<DialogObservation>? Observation;
    public event Action<string>? Fault;
    public Func<string, string?, bool>? ApplicationAllowed { get; set; }
    public bool Enabled
    {
        get => enabled;
        set
        {
            if (enabled == value) return;
            enabled = value;
            Interlocked.Increment(ref generation);
            if (!value) Enqueue(ClearSessions);
        }
    }
    public bool HooksActive => hooks.Count > 0;

    public DialogEngine(IEnumerable<IDialogAdapter>? adapters = null)
    {
        this.adapters = adapters?.ToArray() ?? [new CommonDialogAdapter()];
        callback = OnWindowEvent;
        var worker = new Thread(Work) { IsBackground = true, Name = "PathHistory UI Automation" };
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
        foreach (var (first, last) in new[] { (Native.Foreground, Native.Foreground), (Native.DialogStart, Native.DialogEnd),
                     (Native.Create, Native.Hide), (Native.Invoked, Native.Invoked) })
        {
            var hook = Native.SetWinEventHook(first, last, 0, callback, 0, 0, 2);
            if (hook != 0) hooks.Add(hook);
        }
    }

    private void ClearSessions()
    {
        foreach (var session in sessions.Values) Unsubscribe(session);
        sessions.Clear(); buttons.Clear();
    }

    private void Work()
    {
        foreach (var work in queue.GetConsumingEnumerable())
        {
            try { work(); }
            catch (Exception ex) { Fault?.Invoke(ex.GetType().Name); }
        }
        ClearSessions();
        queue.Dispose();
    }

    private bool Enqueue(Action work)
    {
        try { return !disposed && queue.TryAdd(work); }
        catch (InvalidOperationException) { return false; }
    }

    private void OnWindowEvent(nint hook, uint kind, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (!enabled || hwnd == 0) return;
        if (kind == Native.Invoked)
        {
            if (child == 0 && buttons.TryGetValue(hwnd, out var match))
                Enqueue(() => Signal(match.Session, match.Confirm, time));
            return;
        }
        if (obj != 0 || child != 0) return;
        if (kind is Native.Destroy or Native.Hide or Native.DialogEnd)
        {
            if (sessions.ContainsKey(hwnd)) Enqueue(() => Close(hwnd, kind == Native.Destroy, time));
            return;
        }
        if (Native.Class(hwnd) != "#32770" || Native.GetAncestor(hwnd, 2) != hwnd) return;
        var window = WindowTarget.From(hwnd);
        var owner = Native.GetWindow(hwnd, 4);
        var current = Volatile.Read(ref generation);
        Enqueue(() =>
        {
            if (owner != 0 && sessions.TryGetValue(owner, out var parent) && parent.Target.ProcessId == window.ProcessId)
                parent.InterruptionAt = time;
            Inspect(window, current);
        });
    }

    private DialogControls? Identify(WindowTarget target)
    {
        if (!target.IsLive || target.ProcessId == Environment.ProcessId || Native.Class(target.Handle) != "#32770") return null;
        var root = AutomationElement.FromHandle(target.Handle);
        return adapters.Select(adapter => adapter.Inspect(target, root)).FirstOrDefault(result => result is not null);
    }

    private void Inspect(WindowTarget target, int current, int attempt = 0)
    {
        if (!enabled || current != Volatile.Read(ref generation) || !target.IsLive || sessions.ContainsKey(target.Handle) || sessions.Count >= 32) return;
        var clock = Stopwatch.StartNew();
        using var process = Process.GetProcessById((int)target.ProcessId);
        string? executable = null;
        try { executable = process.MainModule?.FileName; }
        catch (System.ComponentModel.Win32Exception) { }
        if (ApplicationAllowed?.Invoke(process.ProcessName, executable) == false) return;
        var controls = Identify(target);
        if (controls is null)
        {
            if (attempt < 4)
                _ = Task.Delay(150).ContinueWith(_ => Enqueue(() => Inspect(target, current, attempt + 1)), TaskScheduler.Default);
            return;
        }
        var title = Native.Title(target.Handle);
        var session = new Session(target, process.ProcessName, executable, title,
            CommonDialogAdapter.Classify(controls, title), controls, clock.Elapsed.TotalMilliseconds, current);
        if (!target.IsLive || !sessions.TryAdd(target.Handle, session)) return;
        var confirmId = controls.Confirm!.GetRuntimeId();
        var cancelId = controls.Cancel!.GetRuntimeId();
        session.AcceptHandle = controls.Confirm.Current.NativeWindowHandle;
        session.CancelHandle = controls.Cancel.Current.NativeWindowHandle;
        if (session.AcceptHandle != 0) buttons[session.AcceptHandle] = (session, true);
        if (session.CancelHandle != 0) buttons[session.CancelHandle] = (session, false);
        session.Invoke = (sender, _) =>
        {
            if (sender is not AutomationElement button) return;
            try
            {
                var id = button.GetRuntimeId();
                var time = unchecked((uint)Environment.TickCount);
                if (id.SequenceEqual(confirmId)) Enqueue(() => Signal(session, true, time));
                if (id.SequenceEqual(cancelId)) Enqueue(() => Signal(session, false, time));
            }
            catch (ElementNotAvailableException) { }
        };
        session.Change = (_, _) => QueueSnapshot(session);
        session.Selection = (_, _) => QueueSnapshot(session);
        session.Structure = (_, _) => QueueSnapshot(session);
        if (controls.AddressToolbar is { } address)
        {
            Automation.AddAutomationPropertyChangedEventHandler(address, TreeScope.Element, session.Change, AutomationElement.NameProperty);
            Automation.AddStructureChangedEventHandler(address, TreeScope.Children, session.Structure);
        }
        Automation.AddAutomationEventHandler(InvokePattern.InvokedEvent, controls.Root, TreeScope.Descendants, session.Invoke);
        Automation.AddAutomationPropertyChangedEventHandler(controls.FileName, TreeScope.Element, session.Change, ValuePattern.ValueProperty);
        Automation.AddAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, controls.Root, TreeScope.Descendants, session.Selection);
        Automation.AddAutomationEventHandler(SelectionItemPattern.ElementAddedToSelectionEvent, controls.Root, TreeScope.Descendants, session.Selection);
        Snapshot(session);
        Emit(session, DialogOutcome.Detected, [], 0, "WinEvent/UIA");
        foreach (var delay in new[] { 100, 350, 800 })
            _ = Task.Delay(delay).ContinueWith(_ => Enqueue(() => Snapshot(session)), TaskScheduler.Default);
    }

    private void QueueSnapshot(Session session)
    {
        if (Interlocked.Exchange(ref session.SnapshotQueued, 1) != 0) return;
        if (!Enqueue(() =>
        {
            Volatile.Write(ref session.SnapshotQueued, 0);
            Snapshot(session);
        })) Volatile.Write(ref session.SnapshotQueued, 0);
    }

    private void Snapshot(Session session)
    {
        if (!enabled || session.Generation != Volatile.Read(ref generation) || session.Closed || !session.Target.IsLive) return;
        var directory = CommonDialogAdapter.Directory(session.Controls);
        if (directory is not null) session.Directory = directory;
        session.Paths = CommonDialogAdapter.Candidates(session.Controls, session.Kind, directory);
        if (session.Signal == true && !session.Paths.SequenceEqual(session.SignalPaths, StringComparer.OrdinalIgnoreCase))
        {
            session.Signal = null;
            session.SignalPaths = [];
        }
    }

    private void Signal(Session session, bool confirmed, uint time)
    {
        if (!enabled || session.Generation != Volatile.Read(ref generation) || session.Signal == false) return;
        if (confirmed && session.Target.IsLive)
        {
            try { Snapshot(session); }
            catch (ElementNotAvailableException) { }
        }
        session.Signal = confirmed;
        session.SignalTime = time;
        session.SignalPaths = session.Paths;
        if (confirmed && session.Target.IsLive)
        {
            // A dialog that remains open after invocation may have navigated or rejected the candidate.
            var signalTime = session.SignalTime;
            _ = Task.Delay(1200).ContinueWith(_ => Enqueue(() =>
            {
                if (!session.Closed && session.SignalTime == signalTime && session.Target.IsLive)
                {
                    session.Signal = null;
                    session.SignalPaths = [];
                }
            }), TaskScheduler.Default);
        }
    }

    private void Close(nint handle, bool destroyed, uint time)
    {
        if (!sessions.TryGetValue(handle, out var session) || session.Closed) return;
        if (!destroyed && session.Target.IsLive) return;
        session.Closed = true;
        session.ClosedAt = time;
        sessions.TryRemove(handle, out _);
        _ = Task.Delay(250).ContinueWith(_ => Enqueue(() => Complete(session)), TaskScheduler.Default);
    }

    private void Complete(Session session)
    {
        buttons.TryRemove(new KeyValuePair<nint, (Session, bool)>(session.AcceptHandle, (session, true)));
        buttons.TryRemove(new KeyValuePair<nint, (Session, bool)>(session.CancelHandle, (session, false)));
        try
        {
            if (!enabled || session.Generation != Volatile.Read(ref generation)) return;
            var result = CaptureDecision.Evaluate(session.Signal, session.SignalPaths.Length,
                session.SignalTime, session.ClosedAt, session.InterruptionAt);
            if (result == DialogOutcome.Cancelled) Finish(session, result, []);
            else _ = ConfirmWithShellAsync(session, result);
        }
        // Removing handlers from a closed dialog can block this worker for seconds, so it runs after the outcome started.
        finally { Unsubscribe(session); }
    }

    // Enter, double-click, slow application validation and answered overwrite prompts leave no usable button
    // evidence. The Windows recent-items record of the accepted path then serves as positive confirmation.
    private async Task ConfirmWithShellAsync(Session session, DialogOutcome result)
    {
        string[] candidates = [.. session.SignalPaths.Concat(session.Paths).Distinct(StringComparer.OrdinalIgnoreCase)];
        string[] accepted = [];
        for (var attempt = 0; attempt < 2 && accepted.Length == 0; attempt++)
        {
            if (attempt > 0)
            {
                // Invocation evidence is sufficient on its own, so a confirmed capture is not delayed.
                if (result == DialogOutcome.Confirmed) break;
                await Task.Delay(750).ConfigureAwait(false);
            }
            try
            {
                accepted = await Task.Run(() => ShellRecent.Confirm(session.DetectedAt, candidates, session.Directory))
                    .WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (TimeoutException) { break; }
            catch (Exception ex) { Fault?.Invoke("Recent items " + ex.GetType().Name); break; }
        }
        // Finish needs no UI Automation, so it does not wait behind the worker queue.
        Finish(session, result, accepted);
    }

    private void Finish(Session session, DialogOutcome result, string[] recorded)
    {
        if (!enabled || session.Generation != Volatile.Read(ref generation)) return;
        if (recorded.Length > 0)
        {
            Emit(session, DialogOutcome.Confirmed, recorded, 0.9, result == DialogOutcome.Confirmed
                ? "Accept invocation + Windows recent-items record" : "Windows recent-items record + dialog close");
            return;
        }
        var method = result switch
        {
            DialogOutcome.Confirmed => "Accept invocation + dialog close",
            DialogOutcome.Cancelled => "Cancel invocation",
            _ when session.Signal == true => "Accept observed; destination or outcome uncertain",
            _ => "Close without confirmation evidence"
        };
        Emit(session, result, result == DialogOutcome.Confirmed ? session.SignalPaths : [], result == DialogOutcome.Confirmed ? 0.8 : 0, method);
    }

    private static void Unsubscribe(Session session)
    {
        if (session.Controls.AddressToolbar is { } address)
        {
            TryRemove(() => Automation.RemoveAutomationPropertyChangedEventHandler(address, session.Change!));
            TryRemove(() => Automation.RemoveStructureChangedEventHandler(address, session.Structure!));
        }
        TryRemove(() => Automation.RemoveAutomationEventHandler(InvokePattern.InvokedEvent, session.Controls.Root, session.Invoke!));
        TryRemove(() => Automation.RemoveAutomationPropertyChangedEventHandler(session.Controls.FileName, session.Change!));
        TryRemove(() => Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementSelectedEvent, session.Controls.Root, session.Selection!));
        TryRemove(() => Automation.RemoveAutomationEventHandler(SelectionItemPattern.ElementAddedToSelectionEvent, session.Controls.Root, session.Selection!));
    }

    private static void TryRemove(Action remove)
    {
        try { remove(); }
        catch (Exception ex) when (ex is ElementNotAvailableException or System.Runtime.InteropServices.COMException or ArgumentException) { }
    }

    private void Emit(Session session, DialogOutcome outcome, string[] paths, double confidence, string method) =>
        Observation?.Invoke(new(session.Target, session.Application, session.Executable, session.Title, session.Kind,
            outcome, paths, method, confidence, DateTimeOffset.UtcNow, session.Controls.Adapter,
            session.Controls.AddressToolbar is null ? ["filename:Value", "accept:Invoke", "cancel:Invoke"] :
            ["filename:Value", "accept:Invoke", "cancel:Invoke", "breadcrumb:Name"], session.Duration));

    public Task<string[]> ProbeAsync(WindowTarget target) => RunAsync<string[]>(() =>
    {
        var controls = target.IsLive && sessions.TryGetValue(target.Handle, out var session) && session.Target == target
            ? session.Controls : Identify(target);
        if (controls is null) return [];
        return [controls.AddressToolbar?.Current.Name ?? "<no toolbar>", CommonDialogAdapter.Directory(controls) ?? "<no directory>",
            CommonDialogAdapter.Value(controls.FileName) ?? "<no value>", .. CommonDialogAdapter.Candidates(controls, CommonDialogAdapter.Classify(controls, Native.Title(target.Handle)))];
    }, [], 5);

    public Task<bool> IsDialogAsync(WindowTarget target) => RunAsync(() => Identify(target) is not null, false);
    public Task<string[]> DescribeAsync(WindowTarget target, bool showNames = false) => RunAsync(() =>
    {
        if (!target.IsLive) return [];
        var root = AutomationElement.FromHandle(target.Handle);
        return root.FindAll(TreeScope.Descendants, Condition.TrueCondition).Cast<AutomationElement>().Take(200)
            .Select(e => $"{e.Current.ControlType.ProgrammaticName} id={e.Current.AutomationId} class={e.Current.ClassName}{(showNames ? $" name={e.Current.Name}" : "")} patterns={string.Join(',', e.GetSupportedPatterns().Select(p => p.ProgrammaticName))}").ToArray();
    }, []);

    public Task<bool> InsertAsync(WindowTarget target, string path) => RunAsync(() =>
    {
        if (!WindowsPath.TryParse(path, out var parsed) || Identify(target) is not { } controls
            || (!Native.SetForegroundWindow(target.Handle) && WindowTarget.Foreground != target)
            || WindowTarget.Foreground != target || !controls.FileName.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)) return false;
        ((ValuePattern)pattern).SetValue(parsed.Display);
        return target.IsLive && string.Equals(CommonDialogAdapter.Value(controls.FileName), parsed.Display, StringComparison.OrdinalIgnoreCase);
    }, false);

    public Task<bool> NavigateAsync(WindowTarget target, string directory) =>
        RunAsync(() => Navigate(target, directory, Stopwatch.GetTimestamp()), false, 7);

    private bool Navigate(WindowTarget target, string directory, long started)
    {
        if (!CommonDialogAdapter.IsFilesystemPath(directory) || directory.Any(char.IsControl) || Identify(target) is not { AddressToolbar: not null } controls)
            return false;
        if (!Native.SetForegroundWindow(target.Handle) && WindowTarget.Foreground != target) { Fault?.Invoke("Focus restore refused"); return false; }
        if (Stopwatch.GetElapsedTime(started).TotalSeconds > 4 || !Native.ModifiersReleased || WindowTarget.Foreground != target) return false;
        if (!Native.Press((0x12, false), (0x44, false), (0x44, true), (0x12, true))) return false;
        for (var attempt = 0; attempt < 8 && WindowTarget.Foreground == target; attempt++)
        {
            Thread.Sleep(35);
            var editor = AutomationElement.FocusedElement;
            if (editor?.Current.ControlType != ControlType.Edit
                || editor.Current.ProcessId != target.ProcessId || editor.Equals(controls.FileName)) continue;
            var element = editor;
            var isAddress = false;
            for (var level = 0; level < 6 && element is not null; level++)
            {
                if (element.Current.ClassName == "Address Band Root" && element.Current.AutomationId == "41477") { isAddress = true; break; }
                element = TreeWalker.RawViewWalker.GetParent(element);
            }

            if (!isAddress || editor.Current.AutomationId != "41477" || !editor.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)) continue;
            ((ValuePattern)pattern).SetValue(directory);
            if (Stopwatch.GetElapsedTime(started).TotalSeconds > 4 || !target.IsLive || WindowTarget.Foreground != target || !editor.Equals(AutomationElement.FocusedElement)
                || !Native.ModifiersReleased || !string.Equals(CommonDialogAdapter.Value(editor), directory, StringComparison.OrdinalIgnoreCase)) { Fault?.Invoke("Address edit verification failed"); return false; }
            if (!Native.Press((0x0d, false), (0x0d, true))) return false;

            for (var check = 0; check < 8 && target.IsLive; check++)
            {
                Thread.Sleep(50);
                try
                {
                    if (string.Equals(CommonDialogAdapter.Directory(controls)?.TrimEnd('\\'), directory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                catch (ElementNotAvailableException) { }
            }
            return false;
        }
        return false;
    }

    private async Task<T> RunAsync<T>(Func<T> action, T fallback, int timeout = 2)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var queued = Stopwatch.GetTimestamp();
        if (!Enqueue(() =>
        {
            if (Stopwatch.GetElapsedTime(queued) >= TimeSpan.FromSeconds(1.5)) return;
            try { completion.TrySetResult(action()); }
            catch (Exception ex) { Fault?.Invoke(ex.GetType().Name); completion.TrySetResult(fallback); }
        })) return fallback;
        try { return await completion.Task.WaitAsync(TimeSpan.FromSeconds(timeout)); }
        catch (TimeoutException) { return fallback; }
    }

    // Dispose on the same dispatcher that installed the WinEvent hooks.
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        enabled = false;
        foreach (var hook in hooks) Native.UnhookWinEvent(hook);
        hooks.Clear();
        queue.CompleteAdding();
    }

    private sealed class Session(WindowTarget target, string application, string? executable, string title,
        DialogKind kind, DialogControls controls, double duration, int generation)
    {
        public WindowTarget Target { get; } = target;
        public string Application { get; } = application;
        public string? Executable { get; } = executable;
        public string Title { get; } = title;
        public DialogKind Kind { get; } = kind;
        public DialogControls Controls { get; } = controls;
        public double Duration { get; } = duration;
        public DateTimeOffset DetectedAt { get; } = DateTimeOffset.UtcNow;
        public string? Directory { get; set; }
        public string[] Paths { get; set; } = [];
        public bool? Signal { get; set; }
        public uint SignalTime { get; set; }
        public uint ClosedAt { get; set; }
        public uint? InterruptionAt { get; set; }
        public int Generation { get; } = generation;
        public string[] SignalPaths { get; set; } = [];
        public bool Closed { get; set; }
        public nint AcceptHandle { get; set; }
        public nint CancelHandle { get; set; }
        public int SnapshotQueued;
        public StructureChangedEventHandler? Structure { get; set; }
        public AutomationEventHandler? Invoke { get; set; }
        public AutomationEventHandler? Selection { get; set; }
        public AutomationPropertyChangedEventHandler? Change { get; set; }
    }
}
