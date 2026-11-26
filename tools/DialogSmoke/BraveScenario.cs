using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;
using Microsoft.Extensions.Logging.Abstractions;
using PathHistory.Application;
using PathHistory.Core;
using PathHistory.Storage;
using PathHistory.Windows;

internal static class BraveScenario
{
    internal static async Task<bool> Run(string executable, string root, DialogEngine engine, List<DialogObservation> observed, bool accept)
    {
        var profile = Path.Combine(root, "Brave profile");
        Directory.CreateDirectory(Path.Combine(profile, "Default"));
        File.WriteAllText(Path.Combine(profile, "Default", "Preferences"), JsonSerializer.Serialize(new
        {
            download = new { prompt_for_download = true, default_directory = root }
        }));
        var name = "pathhistory-save-fixture-" + Guid.NewGuid().ToString("N") + ".zip";
        var zip = Path.Combine(root, "Fixture source.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var contents = new StreamWriter(archive.CreateEntry("sample.txt").Open())) contents.Write("PathHistory test.");
        var html = Path.Combine(root, "fixture.html");
        var data = Convert.ToBase64String(File.ReadAllBytes(zip));
        File.WriteAllText(html, $"""
            <!doctype html><title>PathHistory Save As Fixture</title>
            <a id="save" href="data:application/zip;base64,{data}" download="{name}">Download the fixture ZIP</a>
            <script>setTimeout(() => document.getElementById("save").click(), 500)</script>
            """);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        foreach (var argument in new[] { "--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check", "--disable-extensions", new Uri(html).AbsoluteUri })
            start.ArgumentList.Add(argument);
        using var browser = Process.Start(start) ?? throw new InvalidOperationException("Could not start Brave.");
        Console.WriteLine($"Started isolated Brave process {browser.Id}.");
        var store = new HistoryStore(Path.Combine(root, "test-history.db"));
        using var history = new HistoryService(store, NullLogger<HistoryService>.Instance);
        bool IsFixture(uint pid) => pid == browser.Id || IsChildOf(pid, (uint)browser.Id);
        void Observe(DialogObservation item)
        {
            if (item.Application == "brave" && IsFixture(item.Target.ProcessId)) history.Observe(item);
        }
        engine.Observation += Observe;
        string? destination = null;
        try
        {
            DialogObservation? detected = null;
            for (var i = 0; i < 180 && detected is null; i++)
            {
                detected = observed.LastOrDefault(item => item.Application == "brave" && IsFixture(item.Target.ProcessId)
                    && item.Outcome == DialogOutcome.Detected);
                if (detected is null) await Task.Delay(100);
            }
            if (detected is null)
            {
                Console.WriteLine("FAIL: no Brave Save As detection. Foreground PID " + WindowTarget.Foreground.ProcessId);
                var foreground = WindowTarget.Foreground;
                if (IsFixture(foreground.ProcessId) && foreground.IsDialogWindow)
                    foreach (var element in await engine.DescribeAsync(foreground, true)) Console.WriteLine(element);
                return false;
            }
            string[] fields = [];
            for (var attempt = 0; attempt < 4 && fields.Length < 4; attempt++)
            {
                fields = await engine.ProbeAsync(detected.Target);
                if (fields.Length < 4) await Task.Delay(200);
            }
            Console.WriteLine($"Address label: {fields.FirstOrDefault()}; resolved = {fields.Length > 3}.");
            destination = fields.Skip(3).SingleOrDefault(path => Path.GetFileName(path) == name);
            if (destination is null || File.Exists(destination))
                throw new InvalidOperationException("Could not safely determine the destination of the fixture ZIP.");
            await Task.Run(() =>
            {
                var rootElement = AutomationElement.FromHandle(detected.Target.Handle);
                var button = rootElement.FindFirst(TreeScope.Descendants, new AndCondition(
                    new PropertyCondition(AutomationElement.AutomationIdProperty, accept ? "1" : "2"),
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));
                var handle = button?.Current.NativeWindowHandle ?? 0;
                if (handle == 0 || WindowTarget.From(handle).ProcessId != detected.Target.ProcessId || !PostMessage(handle, 0x00f5, 0, 0))
                    throw new InvalidOperationException("Could not invoke the test action in the isolated Brave dialog.");
            });
            for (var i = 0; i < 150 && ((accept && (!File.Exists(destination) || store.Statistics().Events == 0)) ||
                observed.All(item => item.Target != detected.Target || item.Outcome == DialogOutcome.Detected)); i++) await Task.Delay(100);
            var final = observed.LastOrDefault(item => item.Target == detected.Target && item.Outcome != DialogOutcome.Detected);
            var saved = File.Exists(destination);
            var rows = store.Query(new HistoryQuery(), new RankingWeights(), DateTimeOffset.UtcNow);
            var success = accept
                ? saved && final?.Outcome == DialogOutcome.Confirmed
                    && rows.Any(item => item.Kind == LocationKind.File && item.Path.Equals(destination, StringComparison.OrdinalIgnoreCase) && item.Operation == "Save")
                    && rows.Any(item => item.Kind == LocationKind.Directory && item.Path.Equals(Path.GetDirectoryName(destination), StringComparison.OrdinalIgnoreCase))
                : !saved && final is not null && final.Outcome != DialogOutcome.Confirmed && rows.Length == 0;
            Console.WriteLine($"{(success ? "PASS" : "FAIL")}: Brave {(accept ? "Save" : "Cancel")}, ZIP created = {saved}, outcome = {final?.Outcome}, history rows = {rows.Length}.");
            return success;
        }
        finally
        {
            engine.Observation -= Observe;
            if (!browser.HasExited)
            {
                browser.Kill(entireProcessTree: true);
                await browser.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
            if (destination is not null && File.Exists(destination))
            {
                using var archive = ZipFile.OpenRead(destination);
                using var contents = new StreamReader(archive.GetEntry("sample.txt")!.Open());
                var expected = archive.Entries.Count == 1 && await contents.ReadToEndAsync() == "PathHistory test.";
                contents.Dispose();
                archive.Dispose();
                if (expected) File.Delete(destination);
            }
        }
    }

    private static bool IsChildOf(uint pid, uint parent)
    {
        var snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new nint(-1)) return false;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            if (!Process32First(snapshot, ref entry)) return false;
            do { if (entry.ProcessId == pid) return entry.ParentId == parent; }
            while (Process32Next(snapshot, ref entry));
            return false;
        }
        finally { CloseHandle(snapshot); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public nuint DefaultHeap;
        public uint ModuleId, Threads, ParentId;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Executable;
    }

    [DllImport("kernel32")] private static extern nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool Process32First(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern bool Process32Next(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32")] private static extern bool CloseHandle(nint handle);
    [DllImport("user32")] private static extern bool PostMessage(nint handle, uint message, nint wParam, nint lParam);
}
