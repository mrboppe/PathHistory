using System.IO;
using System.Windows.Automation;

namespace PathHistory.Windows;

public enum DialogKind { Unknown, Open, Save, Folder, Import, Export }
public enum DialogOutcome { Detected, Confirmed, Cancelled, Unknown }
public sealed record DialogObservation(WindowTarget Target, string Application, string? Executable, string Title,
    DialogKind Kind, DialogOutcome Outcome, IReadOnlyList<string> Paths, string Method, double Confidence,
    DateTimeOffset Timestamp, string Adapter, string[] Properties, double DurationMs, string? Error = null);
public sealed record DialogControls(string Adapter, AutomationElement Root, AutomationElement FileName,
    AutomationElement? AddressToolbar, AutomationElement? Confirm, AutomationElement? Cancel);
public interface IDialogAdapter
{
    DialogControls? Inspect(WindowTarget target, AutomationElement root);
}

public sealed class CommonDialogAdapter : IDialogAdapter
{
    internal static AutomationElement? Find(AutomationElement root, AutomationProperty property, object value) =>
        root.FindFirst(TreeScope.Descendants, new PropertyCondition(property, value));
    internal static string? Value(AutomationElement? element) =>
        element?.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) == true ? ((ValuePattern)pattern).Current.Value : null;

    public DialogControls? Inspect(WindowTarget target, AutomationElement root)
    {
        if (Native.Class(target.Handle) != "#32770") return null;
        var file = root.FindFirst(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.AutomationIdProperty, "1148"), new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit)));
        if (file?.Current.ControlType != ControlType.Edit)
        {
            var host = Find(root, AutomationElement.AutomationIdProperty, "FileNameControlHost");
            file = host is null ? file : Find(host, AutomationElement.ControlTypeProperty, ControlType.Edit);
        }
        file ??= Find(root, AutomationElement.AutomationIdProperty, "1152");
        if (file?.Current.ControlType != ControlType.Edit || file.Current.IsPassword) return null;
        var confirm = Button(root, "1");
        var cancel = Button(root, "2");
        if (confirm?.Current.ControlType != ControlType.Button || cancel?.Current.ControlType != ControlType.Button) return null;
        var navigation = Find(root, AutomationElement.ClassNameProperty, "Breadcrumb Parent");
        var toolbar = navigation is null ? null : Find(navigation, AutomationElement.AutomationIdProperty, "1001");
        return new(toolbar is null ? "Win32Common" : "ShellCommon", root, file, toolbar, confirm, cancel);
    }

    private static AutomationElement? Button(AutomationElement root, string id) =>
        root.FindFirst(TreeScope.Descendants, new AndCondition(
            new PropertyCondition(AutomationElement.AutomationIdProperty, id),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button)));

    internal static string? Directory(DialogControls controls)
    {
        var address = controls.AddressToolbar?.Current.Name;
        if (string.IsNullOrEmpty(address)) return null;
        // The shell toolbar exposes a localized prefix followed by the address.
        var delimiter = address.IndexOf(": ", StringComparison.Ordinal);
        var value = delimiter >= 0 ? address[(delimiter + 2)..] : address;
        return IsFilesystemPath(value) ? value : KnownFolderAddresses.Resolve(value);
    }

    internal static bool IsFilesystemPath(string value) =>
        PathHistory.Core.WindowsPath.TryParse(value, out _);

    internal static DialogKind Classify(DialogControls controls, string title)
    {
        if (title.Contains("export", StringComparison.OrdinalIgnoreCase)) return DialogKind.Export;
        if (title.Contains("import", StringComparison.OrdinalIgnoreCase)) return DialogKind.Import;
        var button = controls.Confirm?.Current.Name.TrimStart('&').Trim();
        if (string.Equals(button, "Save", StringComparison.OrdinalIgnoreCase)) return DialogKind.Save;
        if (string.Equals(button, "Open", StringComparison.OrdinalIgnoreCase)) return DialogKind.Open;
        if (string.Equals(button, "Select Folder", StringComparison.OrdinalIgnoreCase)) return DialogKind.Folder;
        return DialogKind.Unknown;
    }

    internal static string[] Candidates(DialogControls controls, DialogKind kind) => Candidates(controls, kind, Directory(controls));

    internal static string[] Candidates(DialogControls controls, DialogKind kind, string? directory)
    {
        var value = Value(controls.FileName)?.Trim();
        if (string.IsNullOrWhiteSpace(value))
            return kind == DialogKind.Folder && directory is not null ? [directory] : [];
        // Explorer encodes multiple selections as a list of individually quoted names.
        if (value.StartsWith('"') && !value.EndsWith('"')) return [];
        var names = value.StartsWith('"') ? value.Split('"').Where((_, i) => i % 2 == 1).ToArray() : [value];
        return names.Select(name =>
                IsFilesystemPath(name) ? name :
                directory is not null && !Path.IsPathRooted(name) ? Path.Join(directory, name) : null)
            .OfType<string>().Where(IsFilesystemPath).Distinct(StringComparer.OrdinalIgnoreCase).Take(256).ToArray();
    }
}
