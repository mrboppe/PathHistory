using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using PathHistory.Core;

namespace PathHistory.Windows;

public static class ShellPaths
{
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern uint GetDriveType(string root);
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)] private static extern int WNetGetConnection(string local, StringBuilder remote, ref int size);
    [DllImport("shell32", CharSet = CharSet.Unicode)] private static extern nint ILCreateFromPath(string path);
    [DllImport("shell32")] private static extern void ILFree(nint pidl);
    [DllImport("shell32")] private static extern int SHOpenFolderAndSelectItems(nint folder, uint count, nint[]? items, uint flags);

    private static string DrivePath(WindowsPath path) =>
        path.Display.StartsWith(@"\\?\", StringComparison.Ordinal) ? path.Display[4..] : path.Display;

    public static bool? NetworkStatus(WindowsPath path)
    {
        if (path.IsUnc) return true;
        var drive = DrivePath(path);
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Network\{drive[0]}");
            if (key is not null) return true;
        }
        catch (System.Security.SecurityException) { }
        var type = GetDriveType(drive[..3]);
        return type switch { 4 => true, >= 2 and <= 6 => false, _ => null };
    }

    public static WindowsPath? ResolveMapped(WindowsPath path)
    {
        if (path.IsUnc) return path;
        var drive = DrivePath(path);
        var size = 32768;
        var remote = new StringBuilder(size);
        return WNetGetConnection(drive[..2], remote, ref size) == 0
            && WindowsPath.TryParse(remote + @"\" + drive[3..], out var parsed) ? parsed : null;
    }

    public static Availability Check(WindowsPath path, LocationKind kind)
    {
        try
        {
            var directory = File.GetAttributes(path.Display).HasFlag(FileAttributes.Directory);
            return directory == (kind == LocationKind.Directory) ? Availability.Exists : Availability.Missing;
        }
        catch (FileNotFoundException) { return Availability.Missing; }
        catch (DirectoryNotFoundException) { return path.IsUnc ? Availability.Unknown : Availability.Missing; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException) { return Availability.Unknown; }
    }

    public static void Open(HistoryEntry item, string operation)
    {
        var path = operation == "parent" && item.Kind == LocationKind.File ? item.Parent : item.Path;
        if (!WindowsPath.TryParse(path, out var normalized)) throw new ArgumentException("The location is unavailable.");
        if (operation == "select" && item.Kind == LocationKind.File)
        {
            var pidl = ILCreateFromPath(normalized.Display);
            if (pidl == 0) throw new InvalidOperationException("Explorer could not locate the file.");
            try { Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(pidl, 0, null, 0)); }
            finally { ILFree(pidl); }
            return;
        }
        if (operation == "open" && item.Kind == LocationKind.File && new[] { ".exe", ".com", ".bat", ".cmd", ".ps1", ".msi", ".lnk",
            ".url", ".scr", ".pif", ".vbs", ".js", ".wsf", ".hta", ".cpl", ".reg", ".msc", ".appref-ms" }
            .Contains(normalized.Extension, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Open the containing folder to launch this file.");
        using var process = Process.Start(new ProcessStartInfo(normalized.Display) { UseShellExecute = true });
    }
}
