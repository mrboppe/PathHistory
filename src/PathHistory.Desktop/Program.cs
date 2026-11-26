using System.IO;
using System.Threading;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PathHistory.Application;
using PathHistory.Storage;

namespace PathHistory.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        const string name = @"Local\PathHistory.Desktop";
        using var mutex = new Mutex(true, name, out var first);
        if (!first)
        {
            try { using var wake = EventWaitHandle.OpenExisting(name + ".Show"); wake.Set(); }
            catch (WaitHandleCannotBeOpenedException) { }
            return;
        }

        using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show");
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var home = Environment.GetEnvironmentVariable("PATHHISTORY_DATA_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PathHistory");
        try
        {
            Directory.CreateDirectory(home);
            using var container = new ServiceCollection().AddLogging(builder =>
                    builder.AddProvider(new DiagnosticLog(Path.Combine(home, "diagnostics.jsonl"))))
                .AddSingleton(new HistoryStore(Path.Combine(home, "history.db")))
                .AddSingleton<HistoryService>().BuildServiceProvider();
            var history = container.GetRequiredService<HistoryService>();
            if (args.Contains("--enable-startup"))
            {
                DesktopHost.ConfigureStartup(true);
                history.SaveSettingsAsync(history.Settings with { Startup = true }).GetAwaiter().GetResult();
                return;
            }
            if (Environment.GetEnvironmentVariable("PATHHISTORY_DATA_DIR") is null)
                DesktopHost.ConfigureStartup(history.Settings.Startup);
            using var desktop = new DesktopHost(application, history,
                container.GetRequiredService<HistoryStore>(), home);
            var registration = ThreadPool.RegisterWaitForSingleObject(signal,
                (_, _) => application.Dispatcher.BeginInvoke(() => desktop.ShowMain()), null, Timeout.InfiniteTimeSpan, false);
            try
            {
                if (!args.Contains("--background")) application.Dispatcher.BeginInvoke(() => desktop.ShowMain());
                application.Run();
            }
            finally { registration.Unregister(null); }
        }
        catch (Exception ex)
        {
            MessageBox.Show("PathHistory could not start. Verify that your local data directory is accessible.\n\n" + ex.GetType().Name,
                "PathHistory", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
