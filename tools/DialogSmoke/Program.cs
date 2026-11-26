using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using System.Windows.Threading;
using PathHistory.Windows;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 0) { Console.Error.WriteLine("Pass the DialogFixture executable."); return 2; }
        var dispatcher = Dispatcher.CurrentDispatcher;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        using var engine = new DialogEngine();
        var events = new List<DialogObservation>();
        engine.Observation += value => dispatcher.BeginInvoke(() =>
        {
            events.Add(value);
            Console.WriteLine($"{value.Application} ({value.Target.ProcessId}) {value.Kind}: {value.Outcome} ({value.Adapter}, {value.Method})");
        });
        engine.Fault += value => Console.Error.WriteLine(value);
        var failures = 0;
        var clock = Stopwatch.StartNew();
        var directory = Path.Combine(Path.GetTempPath(), "PathHistory Smoke " + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "example.txt"), "sample");
        Directory.CreateDirectory(Path.Combine(directory, "Destination"));
        dispatcher.BeginInvoke(async () =>
        {
            try
            {
                if (!engine.HooksActive) throw new InvalidOperationException("WinEvent hooks unavailable.");
                if (args is ["--brave", var executable])
                {
                    foreach (var accept in new[] { true, false })
                    {
                        var scenario = Directory.CreateDirectory(Path.Combine(directory, accept ? "save" : "cancel")).FullName;
                        if (!await BraveScenario.Run(executable, scenario, engine, events, accept)) failures++;
                    }
                    return;
                }
                foreach (var (kind, action) in new[] { ("open", "cancel"), ("save", "accept"), ("open", "navigate"), ("open", "accept"), ("folder", "accept") })
                {
                    var start = new ProcessStartInfo(args[0]) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                    start.ArgumentList.Add(kind);
                    start.ArgumentList.Add(directory);
                    using var fixture = Process.Start(start)!;
                    try
                    {
                        var found = await WaitFor(() => events.LastOrDefault(e =>
                            e.Target.ProcessId == fixture.Id && e.Outcome == DialogOutcome.Detected));
                        if (found is null)
                        {
                            failures++;
                            Console.WriteLine($"FAIL {kind}/{action}: dialog not detected, foreground PID {WindowTarget.Foreground.ProcessId}");
                            if (WindowTarget.Foreground.ProcessId == fixture.Id) foreach (var row in await engine.DescribeAsync(WindowTarget.Foreground)) Console.WriteLine(row);
                            continue;
                        }
                        Console.WriteLine($"Detected at {clock.ElapsedMilliseconds} ms");
                        Console.WriteLine("Probe: " + string.Join(" | ", await engine.ProbeAsync(found.Target)));
                        if (action == "navigate")
                        {
                            var moved = await engine.NavigateAsync(found.Target, Path.Combine(directory, "Destination"));
                            if (!moved) Console.WriteLine("Post-navigation: " + string.Join(" | ", await engine.ProbeAsync(found.Target)));
                            Console.WriteLine(moved ? "PASS navigation verified" : "FAIL navigation unverified");
                            if (!moved) failures++;
                        }
                        await Task.Delay(950);
                        await Task.Run(() =>
                        {
                            var root = AutomationElement.FromHandle(found.Target.Handle);
                            AutomationElement? Find(string id) => root.FindAll(TreeScope.Descendants,
                                new PropertyCondition(AutomationElement.AutomationIdProperty, id)).Cast<AutomationElement>().FirstOrDefault(element => element.Current.ControlType == (id == "1148" ? ControlType.Edit : ControlType.Button));
                            if (kind == "open" && action == "accept" && Find("1148") is { } edit)
                                ((ValuePattern)edit.GetCurrentPattern(ValuePattern.Pattern)).SetValue("example.txt");
                            Thread.Sleep(200);
                            var button = Find(action == "accept" ? "1" : "2")!;
                            ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                        });
                        var ending = await WaitFor(() => events.LastOrDefault(e =>
                            e.Target == found.Target && e.Outcome != DialogOutcome.Detected));
                        await fixture.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                        var result = (await fixture.StandardOutput.ReadToEndAsync()).Trim();
                        var passed = action == "accept"
                            ? result != "Cancelled" && ending?.Outcome == DialogOutcome.Confirmed && ending.Paths.Contains(result, StringComparer.OrdinalIgnoreCase)
                            : result == "Cancelled" && ending?.Outcome != DialogOutcome.Confirmed;
                        Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {kind}/{action}: fixture={result}, observer={ending?.Outcome}, method={ending?.Method}");
                        if (!passed) failures++;
                    }
                    finally { if (!fixture.HasExited) fixture.Kill(); }
                }
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); failures++; }
            finally { dispatcher.InvokeShutdown(); }
        });
        Dispatcher.Run();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        for (var attempt = 0; Directory.Exists(directory); attempt++)
        {
            try { Directory.Delete(directory, true); }
            catch (IOException) when (attempt < 30) { Thread.Sleep(150); }
        }
        return failures == 0 ? 0 : 1;
    }

    private static async Task<T?> WaitFor<T>(Func<T?> check) where T : class
    {
        for (var attempt = 0; attempt < 140; attempt++)
        {
            if (check() is { } result) return result;
            await Task.Delay(50);
        }
        return null;
    }
}
