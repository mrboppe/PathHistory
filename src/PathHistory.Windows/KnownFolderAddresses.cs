using System.Runtime.InteropServices;
using PathHistory.Core;

namespace PathHistory.Windows;

internal static class KnownFolderAddresses
{
    private const uint DontVerify = 0x4000;
    private const uint NormalDisplay = 0;
    private const uint FileSystemPath = 0x80058000;
    private static readonly Guid[] Folders =
    [
        new("374DE290-123F-4565-9164-39C4925E467B"), // Downloads
        new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"), // Desktop
        new("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), // Documents
        new("33E28130-4E1E-4676-835A-98395C3BC3BB"), // Pictures
        new("4BD8D571-6D19-48D3-BE97-422220080E43"), // Music
        new("18989B1D-99B5-455B-841C-AB7C74E4DDFC")  // Videos
    ];
    private static readonly Lazy<Dictionary<string, string?>> Locations = new(Read);

    internal static string? Resolve(string displayName) => Locations.Value.GetValueOrDefault(displayName);

    private static Dictionary<string, string?> Read()
    {
        var addresses = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Folders)
        {
            if (SHGetKnownFolderIDList(folder, DontVerify, 0, out var item) < 0 || item == 0) continue;
            try
            {
                var label = Name(item, NormalDisplay);
                var value = Name(item, FileSystemPath);
                if (string.IsNullOrEmpty(label) || !WindowsPath.TryParse(value, out var parsed)) continue;
                if (!addresses.TryAdd(label, parsed.Display)
                    && !string.Equals(addresses[label], parsed.Display, StringComparison.OrdinalIgnoreCase))
                    addresses[label] = null;
            }
            finally { ILFree(item); }
        }
        return addresses;
    }

    private static string? Name(nint item, uint format)
    {
        var status = SHGetNameFromIDList(item, format, out var name);
        try { return status >= 0 ? Marshal.PtrToStringUni(name) : null; }
        finally { Marshal.FreeCoTaskMem(name); }
    }

    [DllImport("shell32")] private static extern int SHGetKnownFolderIDList(in Guid folder, uint flags, nint token, out nint item);
    [DllImport("shell32")] private static extern int SHGetNameFromIDList(nint item, uint format, out nint name);
    [DllImport("shell32")] private static extern void ILFree(nint item);
}
