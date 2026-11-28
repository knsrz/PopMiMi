using System.Runtime.InteropServices;
using System.Text;

namespace PopMiMi;

internal static class ClipboardExchange
{
    private const uint UnicodeText = 13;
    internal static async Task<bool> WriteTextAsync(nint window, string text)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(text);
        nint memory = GlobalAlloc(0x42, (nuint)bytes.Length + 2);
        if (memory == 0)
            return false;

        try
        {
            nint data = GlobalLock(memory);
            if (data == 0)
                return false;
            try
            {
                Marshal.Copy(bytes, 0, data, bytes.Length);
            }
            finally
            {
                GlobalUnlock(memory);
            }

            for (int attempt = 0; attempt < 5; attempt++)
            {
                if (OpenClipboard(window))
                {
                    try
                    {
                        if (EmptyClipboard())
                        {
                            if (SetClipboardData(UnicodeText, memory) == 0)
                                return false;

                            memory = 0;
                            return true;
                        }
                    }
                    finally
                    {
                        CloseClipboard();
                    }
                }

                if (attempt < 4)
                    await Task.Delay(25);
            }
            return false;
        }
        finally
        {
            if (memory != 0)
                GlobalFree(memory);
        }
    }

    internal static bool HasContents => CountClipboardFormats() > 0;

    internal static uint Sequence => GetClipboardSequenceNumber();

    // Some applications expose selections only through their own Copy command.
    // Observe an explicit user copy. Injecting Ctrl+C cannot be safely undone.
    internal static async Task<string?> WaitForCopyAsync(nint clipboardWindow, nint foreground,
        nint focus, uint initialSequence, CancellationToken cancellation)
    {
        uint targetProcess = Native.ProcessOf(foreground);
        uint focusProcess = Native.ProcessOf(focus);
        for (int attempt = 0; attempt < 100; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            if (Native.GetForegroundWindow() != foreground || Native.FocusedWindow(foreground) != focus ||
                Native.IsNativePassword(focus))
                return null;
            if (Sequence != initialSequence && OpenClipboard(clipboardWindow))
            {
                try
                {
                    uint owner = Native.ProcessOf(GetClipboardOwner());
                    if (owner == 0 || (owner != targetProcess && owner != focusProcess))
                        return null;
                    string? text = ReadText();
                    return string.IsNullOrWhiteSpace(text) ? null : text;
                }
                finally
                {
                    CloseClipboard();
                }
            }
            await Task.Delay(50, cancellation);
        }
        return null;
    }

    private static string? ReadText()
    {
        if (!IsClipboardFormatAvailable(UnicodeText))
            return null;
        var memory = GetClipboardData(UnicodeText);
        var size = GlobalSize(memory);
        if (size < 2 || size > int.MaxValue)
            return null;

        var data = GlobalLock(memory);
        if (data == 0)
            return null;
        try
        {
            string? text = Marshal.PtrToStringUni(data, (int)size / 2);
            int end = text?.IndexOf('\0') ?? -1;
            return end >= 0 ? text![..end] : text;
        }
        finally
        {
            GlobalUnlock(memory);
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll")]
    private static extern int CountClipboardFormats();

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern nint GetClipboardOwner();

    [DllImport("user32.dll")]
    private static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport("user32.dll")]
    private static extern nint GetClipboardData(uint format);

    [DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("kernel32.dll")]
    private static extern nuint GlobalSize(nint memory);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll")]
    private static extern bool GlobalUnlock(nint memory);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalAlloc(uint flags, nuint size);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint memory);
}
