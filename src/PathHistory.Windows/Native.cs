using System.Runtime.InteropServices;
using System.Text;

namespace PathHistory.Windows;

public readonly record struct WindowTarget(nint Handle, uint ProcessId, uint ThreadId)
{
    public static WindowTarget Foreground => From(Native.GetForegroundWindow());
    public static WindowTarget From(nint handle)
    {
        var thread = Native.GetWindowThreadProcessId(handle, out var process);
        return new(handle, process, thread);
    }
    public bool IsDialogWindow => IsLive && Native.Class(Handle) == "#32770";
    public bool IsLive => Handle != 0 && ProcessId != 0 && this == From(Handle) && Native.IsWindowVisible(Handle);
}

public static class TargetInput
{
    // Screen position just below the text caret of the remembered window, when the application uses a system caret.
    public static (int X, int Y)? Caret(WindowTarget target)
    {
        if (!target.IsLive) return null;
        var info = new Native.GuiThreadInfo { Size = Marshal.SizeOf<Native.GuiThreadInfo>() };
        if (!Native.GetGUIThreadInfo(target.ThreadId, ref info) || info.Caret == 0) return null;
        var point = new Native.Point { X = info.CaretRect.Left, Y = info.CaretRect.Bottom };
        return Native.ClientToScreen(info.Caret, ref point) ? (point.X, point.Y) : null;
    }

    // Restores the remembered window and sends Ctrl+V, as Win+V does after an item is chosen.
    public static bool Paste(WindowTarget target)
    {
        if (!target.IsLive || (!Native.SetForegroundWindow(target.Handle) && WindowTarget.Foreground != target)) return false;
        for (var wait = 0; wait < 20 && WindowTarget.Foreground != target; wait++) Thread.Sleep(25);
        for (var wait = 0; wait < 40 && !Native.ModifiersReleased; wait++) Thread.Sleep(25);
        if (!target.IsLive || WindowTarget.Foreground != target || !Native.ModifiersReleased) return false;
        return Native.Press((0x11, false), (0x56, false), (0x56, true), (0x11, true));
    }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct GuiThreadInfo { public int Size; public uint Flags; public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret; public Rect CaretRect; }
    [DllImport("user32")] internal static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [DllImport("user32")] internal static extern bool ClientToScreen(nint window, ref Point point);

    internal const uint Foreground = 3, DialogStart = 0x10, DialogEnd = 0x11,
        Create = 0x8000, Destroy = 0x8001, Show = 0x8002, Hide = 0x8003, Invoked = 0x8013;
    internal delegate void WinEvent(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32")] internal static extern nint SetWinEventHook(uint first, uint last, nint module, WinEvent callback, uint pid, uint thread, uint flags);
    [DllImport("user32")] internal static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] internal static extern bool SetForegroundWindow(nint window);
    [DllImport("user32")] internal static extern bool IsWindowVisible(nint window);
    [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int capacity);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int capacity);
    [DllImport("user32")] internal static extern nint GetWindow(nint handle, uint command);
    [DllImport("user32")] internal static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32")] internal static extern int GetDlgCtrlID(nint window);
    [DllImport("user32")] internal static extern nint GetDlgItem(nint window, int id);
    [DllImport("user32")] internal static extern bool IsChild(nint parent, nint child);
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern uint SendInput(uint count, Input[] inputs, int size);

    internal static string Class(nint window)
    {
        var value = new StringBuilder(128);
        GetClassName(window, value, value.Capacity);
        return value.ToString();
    }

    internal static string Title(nint window)
    {
        var value = new StringBuilder(512);
        GetWindowText(window, value, value.Capacity);
        return value.ToString();
    }

    internal static bool ModifiersReleased => new[] { 0x10, 0x11, 0x12, 0x5b, 0x5c }.All(key => GetAsyncKeyState(key) >= 0);

    internal static bool Press(params (ushort Key, bool Up)[] keys)
    {
        var inputs = keys.Select(k => new Input { Type = 1, Data = new InputData { Keyboard = new Keyboard { Key = k.Key, Flags = k.Up ? 2u : 0u } } }).ToArray();
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) == inputs.Length;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputData Data; }
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public Keyboard Keyboard;
        [FieldOffset(0)] public Mouse Mouse;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Mouse { public int X, Y; public uint Data, Flags, Time; public nuint Extra; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Keyboard { public ushort Key, Scan; public uint Flags, Time; public nuint Extra; }
}
