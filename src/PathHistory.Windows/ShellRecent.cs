using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using PathHistory.Core;

namespace PathHistory.Windows;

// The common file dialog records each accepted item in the per-user OpenSavePidlMRU list, whether the user clicked
// the accept button, pressed Enter or double-clicked. Only entries that match the observed dialog are ever used.
public static class ShellRecent
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\OpenSavePidlMRU\*";

    public static string[] Confirm(DateTimeOffset since, IReadOnlyCollection<string> candidates, string? directory)
    {
        if (candidates.Count == 0 && directory is null) return [];
        var recent = Read(Math.Clamp(candidates.Count + 2, 3, 34));
        // The list must have changed while the dialog was open. Older entries prove nothing about this dialog.
        if (recent is not { } list || list.Written < since.AddSeconds(-1)) return [];
        return Match(candidates, directory, list.Paths);
    }

    // Matches recorded paths to the dialog's own candidates. An application may append the extension of the selected
    // file type, so "Test" matches "Test.dgn". When the final filename was typed too late to be observed, only the
    // newest record inside the folder the dialog was showing is accepted.
    public static string[] Match(IReadOnlyCollection<string> candidates, string? directory, IReadOnlyList<string> recent)
    {
        var proposed = candidates.Select(Parse).OfType<WindowsPath>().ToArray();
        var accepted = recent.Select(Parse).OfType<WindowsPath>().ToArray();
        var matches = accepted.Where(path => proposed.Any(candidate => Same(path, candidate)))
            .Select(path => path.Display).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (matches.Length > 0 || accepted.Length == 0 || Parse(directory) is not { } folder) return matches;
        var newest = accepted[0];
        return Parse(newest.Parent) is { } parent && parent.Key == folder.Key ? [newest.Display] : [];
    }

    private static WindowsPath? Parse(string? value) => WindowsPath.TryParse(value, out var path) ? path : null;

    private static bool Same(WindowsPath accepted, WindowsPath proposed)
    {
        if (accepted.Key == proposed.Key) return true;
        var added = accepted.Key.Length - proposed.Key.Length - 1;
        return added is >= 1 and <= 16 && accepted.Key.StartsWith(proposed.Key + ".", StringComparison.Ordinal)
            && accepted.Key.AsSpan(proposed.Key.Length + 1).IndexOfAny('.', '\\') < 0;
    }

    private static (DateTimeOffset Written, string[] Paths)? Read(int limit)
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key);
        if (key?.GetValue("MRUListEx") is not byte[] order
            || RegQueryInfoKey(key.Handle, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, out var written) != 0) return null;
        var paths = new List<string>();
        for (var offset = 0; offset + 4 <= order.Length && offset / 4 < limit; offset += 4)
        {
            var index = BitConverter.ToInt32(order, offset);
            if (index < 0) break;
            if (key.GetValue(index.ToString(CultureInfo.InvariantCulture)) is byte[] item && Resolve(item) is { } path) paths.Add(path);
        }
        return (DateTimeOffset.FromFileTime(written), paths.ToArray());
    }

    private static string? Resolve(byte[] item)
    {
        // Check the ITEMIDLIST layout before the shell reads it, then terminate a copy.
        var length = 0;
        while (length + 2 <= item.Length)
        {
            var size = BitConverter.ToUInt16(item, length);
            if (size == 0) break;
            if (size < 3 || length + size > item.Length) return null;
            length += size;
        }
        if (length == 0) return null;
        var pidl = new byte[length + 2];
        Array.Copy(item, pidl, length);
        var buffer = new char[32768];
        if (!SHGetPathFromIDListEx(pidl, buffer, buffer.Length, 0)) return null;
        var end = Array.IndexOf(buffer, '\0');
        return end > 0 ? new string(buffer, 0, end) : null;
    }

    [DllImport("shell32", CharSet = CharSet.Unicode)]
    private static extern bool SHGetPathFromIDListEx(byte[] pidl, [Out] char[] path, int length, int options);
    [DllImport("advapi32", CharSet = CharSet.Unicode)]
    private static extern int RegQueryInfoKey(SafeRegistryHandle key, nint className, nint classLength, nint reserved, nint subKeys,
        nint maxSubKey, nint maxClass, nint values, nint maxValueName, nint maxValue, nint security, out long lastWrite);
}
