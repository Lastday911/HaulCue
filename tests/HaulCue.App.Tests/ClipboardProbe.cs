using System.Runtime.InteropServices;

namespace HaulCue.App.Tests;

// Reads the real clipboard independently of the product code under test.
internal static class ClipboardProbe
{
    private const uint UnicodeText = 13;

    public static string? ReadText()
    {
        if (!Open()) throw new InvalidOperationException("The clipboard could not be opened for reading.");
        try
        {
            var handle = GetClipboardData(UnicodeText);
            if (handle == 0) return null;
            var pointer = GlobalLock(handle);
            if (pointer == 0) return null;
            try { return Marshal.PtrToStringUni(pointer); }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }

    /// <summary>The 32-bit value stored under a registered format name, or null when the format is absent.</summary>
    public static int? ReadFlag(string formatName)
    {
        var format = RegisterClipboardFormatW(formatName);
        if (!Open()) throw new InvalidOperationException("The clipboard could not be opened for reading.");
        try
        {
            var handle = GetClipboardData(format);
            if (handle == 0) return null;
            var pointer = GlobalLock(handle);
            if (pointer == 0) return null;
            try { return Marshal.ReadInt32(pointer); }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }

    /// <summary>Keeps the clipboard open, as another program in the middle of its own copy would.</summary>
    public static IDisposable Hold()
    {
        var holder = new Holder();
        holder.Start();
        return holder;
    }

    private static bool Open()
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            if (OpenClipboard(0)) return true;
            Thread.Sleep(20);
        }

        return false;
    }

    // The clipboard is owned per thread, so the holder needs a thread of its own.
    private sealed class Holder : IDisposable
    {
        private readonly ManualResetEventSlim opened = new();
        private readonly ManualResetEventSlim release = new();
        private readonly Thread thread;
        private bool held;

        public Holder()
        {
            thread = new Thread(() =>
            {
                held = Open();
                opened.Set();
                release.Wait();
                if (held) CloseClipboard();
            });
        }

        public void Start()
        {
            thread.Start();
            opened.Wait();
            if (!held) throw new InvalidOperationException("The clipboard could not be held for the test.");
        }

        public void Dispose()
        {
            release.Set();
            thread.Join();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetClipboardData(uint format);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint RegisterClipboardFormatW(string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalUnlock(nint memory);
}
