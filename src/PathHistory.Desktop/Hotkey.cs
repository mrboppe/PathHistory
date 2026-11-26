using System.Runtime.InteropServices;
using System.Windows.Interop;
using PathHistory.Core;

namespace PathHistory.Desktop;

internal sealed class Hotkey : IDisposable
{
    private readonly HwndSource source = new(new HwndSourceParameters("PathHistory hotkey") { ParentWindow = new nint(-3) });
    private int currentId;
    private KeyboardHook.Registration? hooked;
    private Shortcut? current;
    public event Action? Pressed;
    public bool Registered => currentId != 0 || hooked is not null;

    [DllImport("user32")] private static extern bool RegisterHotKey(nint handle, int id, uint modifiers, uint key);
    [DllImport("user32")] private static extern bool UnregisterHotKey(nint handle, int id);

    public Hotkey() => source.AddHook(Message);

    // An empty gesture removes the shortcut. Returns false when Windows refuses the combination.
    public bool Set(string gesture)
    {
        if (string.IsNullOrWhiteSpace(gesture)) { Release(); current = null; return true; }
        if (!Shortcut.TryParse(gesture, out var shortcut, out var error)) throw new ArgumentException(error);
        if (current == shortcut && Registered) return true;
        var newId = currentId == 300 ? 301 : 300;
        if (RegisterHotKey(source.Handle, newId, (uint)shortcut.Modifiers | 0x4000, shortcut.Key))
        {
            Release();
            currentId = newId;
            current = shortcut;
            return true;
        }
        // Windows keeps most Win+letter shortcuts, such as Shift+Win+V, for itself.
        if (!shortcut.Modifiers.HasFlag(ShortcutModifiers.Win)) return false;
        var registration = KeyboardHook.Register(shortcut, () => source.Dispatcher.BeginInvoke(() => Pressed?.Invoke()));
        if (registration is null) return false;
        Release();
        hooked = registration;
        current = shortcut;
        return true;
    }

    private void Release()
    {
        if (currentId != 0) UnregisterHotKey(source.Handle, currentId);
        currentId = 0;
        hooked?.Dispose();
        hooked = null;
    }

    private nint Message(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0x0312 && currentId != 0 && wParam == currentId)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return 0;
    }

    public void Dispose()
    {
        Release();
        source.Dispose();
    }
}
