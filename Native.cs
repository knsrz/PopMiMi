using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace PopMiMi;

internal static class Native
{
    internal const int LeftDown = 0x0201;
    internal const int LeftUp = 0x0202;
    internal const int RightDown = 0x0204;
    internal const int MiddleDown = 0x0207;
    internal const int MouseWheel = 0x020A;
    internal const int MouseHWheel = 0x020E;
    internal const int XButtonDown = 0x020B;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        internal int X;
        internal int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;

        internal readonly bool Contains(Point p) => p.X >= Left && p.X < Right && p.Y >= Top && p.Y < Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        internal uint Size;
        internal Rect Monitor;
        internal Rect Work;
        internal uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseEvent
    {
        internal Point Position;
        internal uint MouseData;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyEvent
    {
        internal uint Key;
        internal uint ScanCode;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        private int x, y;
        private uint mouseData, flags, time;
        private nuint extraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        internal ushort Key;
        internal ushort Scan;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputValue
    {
        [FieldOffset(0)] internal MouseInput Mouse;
        [FieldOffset(0)] internal KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        internal uint Type;
        internal InputValue Value;

        internal Input(ushort key, bool up)
        {
            Type = 1;
            Value = new InputValue { Keyboard = new KeyboardInput { Key = key, Flags = up ? 2u : 0u } };
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ThreadInfo
    {
        internal uint Size, Flags;
        internal nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal Rect CaretRect;
    }

    internal static bool SendControlKey(ushort key)
    {
        const ushort control = 0x11;
        const ushort shift = 0x10;
        const ushort alt = 0x12;
        if (Down(control) || Down(shift) || Down(alt) || Down(0x5B) || Down(0x5C))
            return false;

        Input[] inputs = [new(control, false), new(key, false), new(key, true), new(control, true)];
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput((uint)inputs.Length, inputs, size);
        if (sent is > 0 and < 4)
        {
            Input[] release = [new(key, true), new(control, true)];
            SendInput((uint)release.Length, release, size);
        }
        return sent == inputs.Length;
    }

    private static bool Down(int key) => GetAsyncKeyState(key) < 0;

    internal static uint ProcessOf(nint window)
    {
        GetWindowThreadProcessId(window, out var process);
        return process;
    }

    internal static nint FocusedWindow(nint foreground)
    {
        if (foreground == 0)
            return 0;

        var info = new ThreadInfo { Size = (uint)Marshal.SizeOf<ThreadInfo>() };
        uint thread = GetWindowThreadProcessId(foreground, out _);
        return thread != 0 && GetGUIThreadInfo(thread, ref info) ? info.Focus : 0;
    }

    internal static bool IsNativePassword(nint window)
    {
        if (window == 0 || (GetWindowLongPtr(window, -16).ToInt64() & 0x20) == 0)
            return false;

        var name = new System.Text.StringBuilder(256);
        GetClassName(window, name, name.Capacity);
        return name.ToString().Contains("Edit", StringComparison.OrdinalIgnoreCase);
    }

    internal static string? ReadEditSelection(nint focus, Point pointer)
    {
        if (focus == 0 || WindowFromPoint(pointer) != focus || IsNativePassword(focus))
            return null;

        var name = new System.Text.StringBuilder(64);
        GetClassName(focus, name, name.Capacity);
        if (!name.ToString().Equals("Edit", StringComparison.OrdinalIgnoreCase))
            return null;

        const uint getSelection = 0x00B0;
        const uint getText = 0x000D;
        const uint abortIfHung = 2;
        if (GetEditRange(focus, getSelection, out int start, out int end, abortIfHung, 200, out _) == 0 ||
            start < 0 || end <= start || end > 1024 * 1024)
            return null;

        var buffer = new System.Text.StringBuilder(end + 1);
        if (GetEditText(focus, getText, buffer.Capacity, buffer, abortIfHung, 200, out var count) == 0 ||
            count < end || buffer.Length < end)
            return null;
        return buffer.ToString(start, end - start);
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static extern nint GetEditRange(nint window, uint message, out int start, out int end,
        uint flags, uint timeout, out nint result);

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
    private static extern nint GetEditText(nint window, uint message, nint capacity, System.Text.StringBuilder text,
        uint flags, uint timeout, out nint result);

    internal static void MakeNonActivating(nint window)
    {
        const int exStyle = -20;
        const int noActivate = 0x08000000;
        const int toolWindow = 0x00000080;
        var style = GetWindowLongPtr(window, exStyle);
        SetWindowLongPtr(window, exStyle, style | noActivate | toolWindow);
    }

    internal static void PositionPopup(nint window, Point pointer, System.Windows.Rect? selection, Size desiredSize)
    {
        nint monitor = MonitorFromPoint(pointer, 2);
        var monitorInfo = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
            return;

        double scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1;
        var work = monitorInfo.Work;
        int width = (int)Math.Ceiling(desiredSize.Width * scale);
        int height = (int)Math.Ceiling(desiredSize.Height * scale);
        int gap = (int)Math.Ceiling(7 * scale);

        int x = Math.Clamp(pointer.X - width / 2, work.Left + gap, Math.Max(work.Left + gap, work.Right - width - gap));
        int top = selection is { } bounds ? (int)Math.Floor(bounds.Top) : pointer.Y - 9;
        int bottom = selection is { } bounds2 ? (int)Math.Ceiling(bounds2.Bottom) : pointer.Y + 9;
        int y = top - height - gap;
        if (y < work.Top + gap)
            y = bottom + gap;
        y = Math.Clamp(y, work.Top + gap, Math.Max(work.Top + gap, work.Bottom - height - gap));

        const uint noActivate = 0x0010;
        SetWindowPos(window, -1, x, y, width, height, noActivate);
    }

    internal static void ApplyWindowChrome(nint hwnd, bool dark, System.Windows.Media.Color caption, System.Windows.Media.Color text)
    {
        // Windows 10 uses the system title bar and border.
        if (hwnd == 0 || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;

        try
        {
            int darkValue = dark ? 1 : 0;
            _ = DwmSetWindowAttribute(hwnd, 20, ref darkValue, sizeof(int));

            int cornerPreference = 2; // DWMWCP_ROUND
            _ = DwmSetWindowAttribute(hwnd, 33, ref cornerPreference, sizeof(int));

            int captionRef = (caption.B << 16) | (caption.G << 8) | caption.R;
            _ = DwmSetWindowAttribute(hwnd, 35, ref captionRef, sizeof(int));

            int textRef = (text.B << 16) | (text.G << 8) | text.R;
            _ = DwmSetWindowAttribute(hwnd, 36, ref textRef, sizeof(int));
        }
        catch (EntryPointNotFoundException)
        {
        }
        catch (DllNotFoundException)
        {
        }
    }

    internal static void PositionWindowNear(nint hwnd, Point pointer, Size dipSize)
    {
        if (hwnd == 0)
            return;

        nint monitor = MonitorFromPoint(pointer, 2);
        var monitorInfo = new MonitorInfo { Size = (uint)Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref monitorInfo))
            return;

        double scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 ? dpi / 96.0 : 1.0;
        var work = monitorInfo.Work;
        int width = (int)Math.Ceiling(dipSize.Width * scale);
        int height = (int)Math.Ceiling(dipSize.Height * scale);
        int margin = (int)Math.Ceiling(16 * scale);
        int offsetY = (int)Math.Ceiling(18 * scale);

        int maxX = Math.Max(work.Left + margin, work.Right - width - margin);
        int maxY = Math.Max(work.Top + margin, work.Bottom - height - margin);
        int x = Math.Clamp(pointer.X - width / 2, work.Left + margin, maxX);
        int y = Math.Clamp(pointer.Y + offsetY, work.Top + margin, maxY);

        const uint noZOrder = 0x0004;
        const uint noActivate = 0x0010;
        SetWindowPos(hwnd, 0, x, y, width, height, noZOrder | noActivate);
    }

    internal delegate nint HookProc(int code, nint message, nint data);
    internal delegate void WinEventProc(nint hook, uint eventType, nint window, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static extern nint SetWindowsHookEx(int kind, HookProc callback, nint module, uint thread);

    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);

    [DllImport("user32.dll")]
    internal static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport("user32.dll")]
    internal static extern nint SetWinEventHook(uint first, uint last, nint module, WinEventProc callback,
        uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    internal static extern bool UnhookWinEvent(nint hook);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandle(string? module);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    internal static extern nint GetAncestor(nint window, uint flags);

    [DllImport("user32.dll")]
    internal static extern nint WindowFromPoint(Point point);

    [DllImport("user32.dll")]
    internal static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    internal static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    internal static extern uint GetDoubleClickTime();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref ThreadInfo info);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, System.Text.StringBuilder text, int length);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(nint monitor, int dpiType, out uint x, out uint y);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}

internal sealed class DesktopEvents : IDisposable
{
    private readonly Native.HookProc mouseHook;
    private readonly Native.HookProc keyHook;
    private readonly Native.WinEventProc foregroundHook;
    private readonly nint mouseHandle, keyHandle, foregroundHandle;

    internal DesktopEvents(Dispatcher dispatcher, Action<int, Native.MouseEvent> mouse,
        Action dismiss, Action foregroundChanged)
    {
        mouseHook = (code, message, data) =>
        {
            if (code >= 0 && (int)message is Native.LeftDown or Native.LeftUp or Native.RightDown or
                Native.MiddleDown or Native.XButtonDown or Native.MouseWheel or Native.MouseHWheel)
            {
                var evt = Marshal.PtrToStructure<Native.MouseEvent>(data);
                if ((evt.Flags & 1) == 0)
                    dispatcher.InvokeAsync(() => mouse((int)message, evt), DispatcherPriority.Input);
            }
            return Native.CallNextHookEx(0, code, message, data);
        };
        keyHook = (code, message, data) =>
        {
            // Read Escape only. Never intercept or suppress keystrokes.
            if (code >= 0 && (int)message is 0x0100 or 0x0104 && Marshal.ReadInt32(data) == 0x1B)
                dispatcher.InvokeAsync(dismiss, DispatcherPriority.Input);
            return Native.CallNextHookEx(0, code, message, data);
        };
        foregroundHook = (_, _, _, _, _, _, _) =>
            dispatcher.InvokeAsync(foregroundChanged, DispatcherPriority.Input);

        nint module = Native.GetModuleHandle(null);
        mouseHandle = Native.SetWindowsHookEx(14, mouseHook, module, 0);
        keyHandle = Native.SetWindowsHookEx(13, keyHook, module, 0);
        foregroundHandle = Native.SetWinEventHook(3, 3, 0, foregroundHook, 0, 0, 0);
        if (mouseHandle == 0 || keyHandle == 0 || foregroundHandle == 0)
        {
            int error = Marshal.GetLastWin32Error();
            Dispose();
            throw new Win32Exception(error);
        }
    }

    public void Dispose()
    {
        if (mouseHandle != 0)
            Native.UnhookWindowsHookEx(mouseHandle);
        if (keyHandle != 0)
            Native.UnhookWindowsHookEx(keyHandle);
        if (foregroundHandle != 0)
            Native.UnhookWinEvent(foregroundHandle);
    }
}
