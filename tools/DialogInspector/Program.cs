using System.Text.Json;
using System.Windows.Threading;
using PathHistory.Windows;

var dispatcher = Dispatcher.CurrentDispatcher;
using var engine = new DialogEngine();
if (!engine.HooksActive)
{
    Console.Error.WriteLine("Windows event registration failed.");
    return 1;
}
engine.Fault += fault => Console.Error.WriteLine(fault);
engine.Observation += value => Console.WriteLine(JsonSerializer.Serialize(args.Contains("--show-paths")
    ? value : value with { Paths = [], Title = "", Executable = null }));
Console.CancelKeyPress += (_, e) => { e.Cancel = true; dispatcher.BeginInvokeShutdown(DispatcherPriority.Normal); };
var index = Array.IndexOf(args, "--navigate");
if (index >= 0 && index + 1 < args.Length || args.Contains("--inspect"))
{
    Console.Error.WriteLine("Focus the target dialog within five seconds.");
    _ = InspectAsync();
}
Dispatcher.Run();
return 0;

async Task InspectAsync()
{
    await Task.Delay(5000);
    var target = WindowTarget.Foreground;
    if (args.Contains("--inspect"))
        foreach (var property in await engine.DescribeAsync(target)) Console.WriteLine(property);
    if (index >= 0 && index + 1 < args.Length)
        Console.WriteLine(await engine.NavigateAsync(target, args[index + 1]) ? "Navigation verified." : "Navigation could not be verified.");
}
