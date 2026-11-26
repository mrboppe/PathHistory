using System.Runtime.InteropServices;
using PathHistory.Core;

namespace PathHistory.Desktop;

// Windows reserves most Win+letter combinations for itself, so RegisterHotKey refuses them. This low-level hook
// takes over only such a configured combination. It compares each key event with the registered shortcuts and keeps
// no key data: everything else passes through untouched. It runs on its own thread so a busy UI never delays typing,
// and it is removed when no reserved shortcut is configured.
internal static class KeyboardHook
{
    private const int KeyboardLowLevel = 13;
    private const uint Fire = 0x8001, Quit = 0x0012;
    private const ushort MaskKey = 0xE8; // Unassigned virtual key, also used by AutoHotkey to mask the Win key.
    private static readonly nuint Marker = 0x50487379;
    private static readonly HookProc callback = Callback;
    private static readonly object gate = new();
    private static Registration[] registrations = [];
    private static uint threadId;
    private static Registration? held;
    private static Registration? fired;

    internal sealed class Registration(Shortcut shortcut, Action pressed) : IDisposable
    {
        public Shortcut Shortcut { get; } = shortcut;
        public Action Pressed { get; } = pressed;
        public void Dispose() => Remove(this);
    }

    public static Registration? Register(Shortcut shortcut, Action pressed)
    {
        lock (gate)
        {
            if (threadId == 0 && !Start()) return null;
            var registration = new Registration(shortcut, pressed);
            Volatile.Write(ref registrations, [.. registrations, registration]);
            return registration;
        }
    }

    private static void Remove(Registration registration)
    {
        lock (gate)
        {
            Volatile.Write(ref registrations, registrations.Where(item => item != registration).ToArray());
            if (registrations.Length > 0 || threadId == 0) return;
            PostThreadMessage(threadId, Quit, 0, 0);
            threadId = 0;
        }
    }

    private static bool Start()
    {
        using var ready = new ManualResetEventSlim();
        var installed = false;
        var thread = new Thread(() =>
        {
            var hook = SetWindowsHookEx(KeyboardLowLevel, callback, GetModuleHandle(null), 0);
            installed = hook != 0;
            threadId = installed ? GetCurrentThreadId() : 0;
            ready.Set();
            if (!installed) return;
            try
            {
                while (GetMessage(out var message, 0, 0, 0) > 0)
                    if (message.Id == Fire && Interlocked.Exchange(ref fired, null) is { } shortcut)
                    {
                        // An intervening key stops the Start menu from opening when Win is released. Injecting it
                        // also lets the popup take the foreground, as a registered hotkey would.
                        Mask();
                        shortcut.Pressed();
                    }
            }
            finally { UnhookWindowsHookEx(hook); }
        }) { IsBackground = true, Name = "PathHistory shortcut hook" };
        thread.Start();
        ready.Wait(TimeSpan.FromSeconds(2));
        return installed;
    }

    private static nint Callback(int code, nint message, nint data)
    {
        if (code >= 0)
        {
            var key = Marshal.PtrToStructure<KeyInfo>(data);
            if (key.ExtraInfo != Marker && Handle(key.Key, message is 0x0100 or 0x0104, message is 0x0101 or 0x0105)) return 1;
        }
        return CallNextHookEx(0, code, message, data);
    }

    private static bool Handle(uint key, bool down, bool up)
    {
        if (held is { } active && key == active.Shortcut.Key)
        {
            // Swallow auto-repeat and the release of a handled shortcut.
            if (up) held = null;
            return true;
        }
        if (!down) return false;
        var current = Volatile.Read(ref registrations);
        if (current.Length == 0) return false;
        var modifiers = Modifiers();
        foreach (var registration in current)
        {
            if (registration.Shortcut.Key != key || registration.Shortcut.Modifiers != modifiers) continue;
            held = registration;
            fired = registration;
            PostThreadMessage(GetCurrentThreadId(), Fire, 0, 0);
            return true;
        }
        return false;
    }

    private static ShortcutModifiers Modifiers()
    {
        static bool Down(int key) => GetAsyncKeyState(key) < 0;
        var value = ShortcutModifiers.None;
        if (Down(0x11)) value |= ShortcutModifiers.Ctrl;
        if (Down(0x12)) value |= ShortcutModifiers.Alt;
        if (Down(0x10)) value |= ShortcutModifiers.Shift;
        if (Down(0x5B) || Down(0x5C)) value |= ShortcutModifiers.Win;
        return value;
    }

    private static void Mask()
    {
        var inputs = new[] { new Input { Type = 1, Data = new() { Keyboard = new() { Key = MaskKey, ExtraInfo = Marker } } },
            new Input { Type = 1, Data = new() { Keyboard = new() { Key = MaskKey, Flags = 2, ExtraInfo = Marker } } } };
        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private delegate nint HookProc(int code, nint message, nint data);
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyInfo { public uint Key, Scan, Flags, Time; public nuint ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Msg { public nint Window; public uint Id; public nint WParam, LParam; public uint Time; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }
    // INPUT is sized by its largest member, MOUSEINPUT.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nuint ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public nuint ExtraInfo; }

    [DllImport("user32", SetLastError = true)] private static extern nint SetWindowsHookEx(int kind, HookProc callback, nint module, uint thread);
    [DllImport("user32")] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] private static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32")] private static extern int GetMessage(out Msg message, nint window, uint min, uint max);
    [DllImport("user32")] private static extern bool PostThreadMessage(uint thread, uint message, nint wParam, nint lParam);
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
