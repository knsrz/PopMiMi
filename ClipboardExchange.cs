using System.Runtime.InteropServices;
using System.Text;

namespace PopMiMi;

internal static class ClipboardExchange
{
    private const uint UnicodeText = 13;
    private const int MaximumBackupBytes = 32 * 1024 * 1024;
    private static readonly uint Html = RegisterClipboardFormat("HTML Format");
    private static readonly uint Rtf = RegisterClipboardFormat("Rich Text Format");

    internal static async Task<bool> WriteTextAsync(nint window, string text)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(text);
        // Use native Unicode text so our own copies can be backed up without opaque OLE metadata.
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

    internal static async Task<string?> GetSelectionAsync(nint clipboardWindow, nint foreground,
        nint focus, CancellationToken cancellation)
    {
        using var backup = Backup(clipboardWindow);
        if (backup is null || cancellation.IsCancellationRequested ||
            Native.GetForegroundWindow() != foreground || Native.FocusedWindow(foreground) != focus ||
            GetClipboardSequenceNumber() != backup.Sequence || !Native.SendControlKey(0x43))
            return null;

        // Once Ctrl+C has been sent, complete restoration even if the gesture becomes stale.
        uint targetProcess = Native.ProcessOf(foreground);
        uint focusProcess = Native.ProcessOf(focus);
        for (int attempt = 0; attempt < 18; attempt++)
        {
            await Task.Delay(20);
            if (GetClipboardSequenceNumber() == backup.Sequence || !OpenClipboard(clipboardWindow))
                continue;

            try
            {
                uint current = GetClipboardSequenceNumber();
                if (current == backup.Sequence)
                    continue;

                uint clipboardProcess = Native.ProcessOf(GetClipboardOwner());
                if (clipboardProcess == 0 || (clipboardProcess != targetProcess && clipboardProcess != focusProcess))
                    return null;

                string? copied = ReadText();
                if (!backup.Restore())
                    return null;

                return cancellation.IsCancellationRequested || string.IsNullOrWhiteSpace(copied) ? null : copied;
            }
            finally
            {
                CloseClipboard();
            }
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

    private static Snapshot? Backup(nint clipboardWindow)
    {
        if (!OpenClipboard(clipboardWindow))
            return null;

        var entries = new List<FormatData>();
        bool complete = false;
        try
        {
            int remaining = MaximumBackupBytes;
            int expectedFormats = CountClipboardFormats();
            uint format = 0;
            while ((format = EnumClipboardFormats(format)) != 0)
            {
                // Only clone movable bytes with understood formats. OLE objects, images, and files can have private data.
                if (format is not (1 or 7 or 13 or 16) && format != Html && format != Rtf)
                    return null;

                var original = GetClipboardData(format);
                var length = GlobalSize(original);
                if (length == 0 || length > (nuint)remaining)
                    return null;

                nint copy = CloneMemory(original, (int)length);
                if (copy == 0)
                    return null;
                entries.Add(new FormatData(format, copy));
                remaining -= (int)length;
            }

            if (entries.Count != expectedFormats)
                return null;
            var snapshot = new Snapshot(GetClipboardSequenceNumber(), entries);
            complete = true;
            return snapshot;
        }
        finally
        {
            CloseClipboard();
            if (!complete)
                entries.ForEach(entry => GlobalFree(entry.Memory));
        }
    }

    private static nint CloneMemory(nint handle, int length)
    {
        nint input = GlobalLock(handle);
        if (input == 0)
            return 0;

        nint copy = GlobalAlloc(2, (nuint)length);
        try
        {
            nint output = GlobalLock(copy);
            if (output == 0)
            {
                if (copy != 0)
                    GlobalFree(copy);
                return 0;
            }

            try
            {
                byte[] bytes = new byte[length];
                Marshal.Copy(input, bytes, 0, length);
                Marshal.Copy(bytes, 0, output, length);
            }
            finally
            {
                GlobalUnlock(copy);
            }
            return copy;
        }
        finally
        {
            GlobalUnlock(handle);
        }
    }

    private sealed class FormatData(uint format, nint memory)
    {
        internal uint Format { get; } = format;
        internal nint Memory { get; set; } = memory;
    }

    private sealed class Snapshot(uint sequence, List<FormatData> entries) : IDisposable
    {
        internal uint Sequence { get; } = sequence;

        internal bool Restore()
        {
            if (!EmptyClipboard())
                return false;

            bool success = true;
            foreach (var item in entries)
            {
                if (SetClipboardData(item.Format, item.Memory) != 0)
                    item.Memory = 0;
                else
                    success = false;
            }
            return success;
        }

        public void Dispose()
        {
            foreach (var item in entries)
                if (item.Memory != 0)
                    GlobalFree(item.Memory);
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
    private static extern uint EnumClipboardFormats(uint format);

    [DllImport("user32.dll", EntryPoint = "RegisterClipboardFormatW", CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormat(string format);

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
