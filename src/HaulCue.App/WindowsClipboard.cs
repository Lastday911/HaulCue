using System.Runtime.InteropServices;

namespace HaulCue.App;

/// <summary>
/// Puts text on the Windows clipboard from any thread, without a window and
/// without taking the focus. The entry is marked so that
/// Windows keeps it out of the clipboard history and never syncs it to other
/// devices: it contains the position of the truck.
/// </summary>
internal static class WindowsClipboard
{
    private const uint UnicodeText = 13;
    private const uint Moveable = 0x0002;
    private const int Attempts = 10;
    private const int RetryMilliseconds = 20;
    private static readonly nint MessageOnlyParent = -3;

    private static readonly uint HistoryFormat = RegisterClipboardFormatW("CanIncludeInClipboardHistory");
    private static readonly uint CloudFormat = RegisterClipboardFormatW("CanUploadToCloudClipboard");
    private static readonly uint MonitorFormat = RegisterClipboardFormatW("ExcludeClipboardContentFromMonitorProcessing");

    /// <summary>False when another program kept the clipboard busy or Windows refused the data.</summary>
    public static bool TrySetText(string text) => TrySetText(text, GlobalAlloc);

    // The allocator is a parameter so that a test can let Windows run out of memory.
    internal static bool TrySetText(string text, Func<uint, nuint, nint> allocate)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(allocate);
        // Everything that can fail is prepared before the clipboard is emptied,
        // so that a failed copy leaves the previous content in place.
        var memory = Prepare(text, allocate);
        if (memory == 0) return false;
        // Windows documents that data can only be set while a window owns the
        // clipboard. A message-only window is invisible and never takes focus.
        var owner = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, MessageOnlyParent, 0, 0, 0);
        var handedOver = false;
        try
        {
            if (!Open(owner)) return false;
            try
            {
                // From here on the old content is gone; only Windows refusing
                // the prepared text can still leave the clipboard empty.
                if (!EmptyClipboard() || SetClipboardData(UnicodeText, memory) == 0) return false;
                // After a successful call the memory belongs to the clipboard.
                handedOver = true;
                // Best effort: without these the text is still copied.
                SetFlag(HistoryFormat, 0);
                SetFlag(CloudFormat, 0);
                SetFlag(MonitorFormat, 0);
                return true;
            }
            finally { CloseClipboard(); }
        }
        finally
        {
            if (!handedOver) GlobalFree(memory);
            if (owner != 0) DestroyWindow(owner);
        }
    }

    // A moveable block holding the text with its terminating zero, or 0.
    private static nint Prepare(string text, Func<uint, nuint, nint> allocate)
    {
        var memory = allocate(Moveable, (nuint)((text.Length + 1) * sizeof(char)));
        if (memory == 0) return 0;
        var target = GlobalLock(memory);
        if (target == 0)
        {
            GlobalFree(memory);
            return 0;
        }

        Marshal.Copy(text.ToCharArray(), 0, target, text.Length);
        Marshal.WriteInt16(target, text.Length * sizeof(char), 0);
        GlobalUnlock(memory);
        return memory;
    }

    private static bool Open(nint owner)
    {
        // Another program may hold the clipboard for a moment while it copies.
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            if (OpenClipboard(owner)) return true;
            if (attempt < Attempts - 1) Thread.Sleep(RetryMilliseconds);
        }

        return false;
    }

    private static void SetFlag(uint format, int value)
    {
        if (format == 0) return;
        var memory = GlobalAlloc(Moveable, sizeof(int));
        if (memory == 0) return;
        var target = GlobalLock(memory);
        if (target == 0)
        {
            GlobalFree(memory);
            return;
        }

        Marshal.WriteInt32(target, value);
        GlobalUnlock(memory);
        if (SetClipboardData(format, memory) == 0) GlobalFree(memory);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(
        uint extendedStyle, string className, string? windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalAlloc(uint flags, nuint bytes);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalFree(nint memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(nint memory);
}
