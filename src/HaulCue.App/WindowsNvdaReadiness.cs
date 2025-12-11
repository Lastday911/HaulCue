using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HaulCue.App;

internal static class WindowsNvdaReadiness
{
    public static bool IsReady(int processId)
    {
        if (processId <= 0) return false;
        var name = @"Local\HaulCue.NvdaReady.v1." + processId.ToString(CultureInfo.InvariantCulture);
        using var signal = OpenEvent(0x00100000, false, name); // SYNCHRONIZE only; never create or set it.
        return !signal.IsInvalid && WaitForSingleObject(signal, 0) == 0;
    }

    [DllImport("kernel32.dll", EntryPoint = "OpenEventW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeWaitHandle OpenEvent(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, string name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeWaitHandle handle, uint timeout);
}
