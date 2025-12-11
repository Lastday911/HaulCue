using System.Runtime.InteropServices;
using System.Text;

namespace HaulCue.App;

public sealed class WindowsInputDesktopGuard : IContinuouslyMonitoredOutputGuard
{
    private const uint DesktopReadObjects = 0x0001;
    private const int UserObjectName = 2;
    private readonly Func<string?> getInputDesktopName;
    private long suppressionGeneration;

    public WindowsInputDesktopGuard()
        : this(GetInputDesktopName)
    {
    }

    public WindowsInputDesktopGuard(Func<string?> getInputDesktopName)
    {
        ArgumentNullException.ThrowIfNull(getInputDesktopName);
        this.getInputDesktopName = getInputDesktopName;
    }

    public long SuppressionGeneration => Interlocked.Read(ref suppressionGeneration);

    public bool IsOutputAllowed
    {
        get
        {
            var allowed = string.Equals(getInputDesktopName(), "Default", StringComparison.OrdinalIgnoreCase);
            if (!allowed) Interlocked.Increment(ref suppressionGeneration);
            return allowed;
        }
    }

    private static string? GetInputDesktopName()
    {
        var desktop = NativeMethods.OpenInputDesktop(0, false, DesktopReadObjects);
        if (desktop == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var name = new StringBuilder(256);
            return NativeMethods.GetUserObjectInformation(
                    desktop,
                    UserObjectName,
                    name,
                    name.Capacity * sizeof(char),
                    out _)
                ? name.ToString()
                : null;
        }
        finally
        {
            NativeMethods.CloseDesktop(desktop);
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr OpenInputDesktop(
            uint flags,
            [MarshalAs(UnmanagedType.Bool)] bool inherit,
            uint desiredAccess);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetUserObjectInformation(
            IntPtr objectHandle,
            int index,
            StringBuilder information,
            int length,
            out int needed);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool CloseDesktop(IntPtr desktop);
    }
}
