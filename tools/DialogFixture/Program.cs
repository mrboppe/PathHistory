using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        var application = new Application();
        var root = new Window { Title = "PathHistory Dialog Fixture", Width = 440, Height = 410 };
        var directory = args.Length > 1 ? args[1] : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        using var sample = args.Length > 1 ? null : new TemporarySamples();
        if (sample is not null) directory = sample.Directory;
        var panel = new StackPanel { Margin = new Thickness(24) };
        var result = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void Add(string title, Func<string> show)
        {
            var button = new Button { Content = title, Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8) };
            button.Click += (_, _) => Report(() => result.Text = show());
            panel.Children.Add(button);
        }
        string Open(bool multiple, bool invalid = false)
        {
            var dialog = new OpenFileDialog { InitialDirectory = directory, Multiselect = multiple, FileName = invalid ? "missing-file.txt" : "" };
            return dialog.ShowDialog(root) == true ? string.Join(Environment.NewLine, dialog.FileNames) : "Cancelled";
        }
        string Save()
        {
            var dialog = new SaveFileDialog { InitialDirectory = directory, FileName = "fixture-output.txt", Filter = "Text files|*.txt" };
            return dialog.ShowDialog(root) == true ? dialog.FileName : "Cancelled";
        }
        string Folder()
        {
            var dialog = new OpenFolderDialog { InitialDirectory = directory };
            return dialog.ShowDialog(root) == true ? dialog.FolderName : "Cancelled";
        }
        string Legacy()
        {
            using var dialog = new System.Windows.Forms.OpenFileDialog { AutoUpgradeEnabled = false, InitialDirectory = directory };
            return dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dialog.FileName : "Cancelled";
        }
        Add("Open file (WPF)", () => Open(false));
        Add("Open multiple files (WPF)", () => Open(true));
        Add("Save file (WPF)", Save);
        Add("Select folder (WPF)", Folder);
        Add("Open file (WinForms legacy)", Legacy);
        Add("Open invalid filename (WPF)", () => Open(false, true));
        Add("Open unavailable network path (WPF)", () =>
            new OpenFileDialog { InitialDirectory = @"\\192.0.2.1\unavailable" }.ShowDialog(root).ToString() ?? "");
        panel.Children.Add(result);
        root.Content = panel;
        if (args.Length > 0)
            root.ContentRendered += (_, _) =>
            {
                Report(() => Console.WriteLine(args[0] switch
                {
                    "open" => Open(false), "multiple" => Open(true), "save" => Save(),
                    "folder" => Folder(), "legacy" => Legacy(), "invalid" => Open(false, true), _ => "Unknown scenario"
                }));
                root.Close();
            };
        application.Run(root);
    }

    private static void Report(Action work)
    {
        try { work(); }
        catch (Exception ex) { Console.Error.WriteLine(ex); }
    }

    private sealed class TemporarySamples : IDisposable
    {
        public string Directory { get; } = Path.Combine(Path.GetTempPath(), "PathHistory Fixture " + Guid.NewGuid());
        public TemporarySamples()
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(Path.Combine(Directory, "example.txt"), "Fixture");
            File.WriteAllText(Path.Combine(Directory, "second example.txt"), "Fixture");
            System.IO.Directory.CreateDirectory(Path.Combine(Directory, "Test folder"));
        }
        public void Dispose() => System.IO.Directory.Delete(Directory, true);
    }
}
