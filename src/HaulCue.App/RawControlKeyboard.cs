using System.Runtime.InteropServices;
using HaulCue.Core;

namespace HaulCue.App;

internal interface IControlKeyInput : IDisposable
{
    bool TryRead(nint input, out ControlKeyStroke stroke);
}

// Receives keyboard packets without hooks, suppressing legacy input, or logging keys.
// Only the Ctrl make/break state leaves this Windows adapter.
internal sealed class RawControlKeyboard : IControlKeyInput
{
    private bool disposed;

    public RawControlKeyboard(nint window)
    {
        RawInputDevice[] devices = [new() { UsagePage = 1, Usage = 6, Flags = 0x100, Target = window }];
        if (!NativeMethods.RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RawInputDevice>()))
            throw new HotkeyConfigurationException(HotkeyFailureKind.ControlInputFailed,
                "controlStop", "Ctrl", nativeError: Marshal.GetLastWin32Error());
    }

    public bool TryRead(nint input, out ControlKeyStroke stroke)
    {
        stroke = default;
        if (disposed) return false;
        var size = (uint)Marshal.SizeOf<RawKeyboardInput>();
        var read = NativeMethods.GetRawInputData(input, 0x10000003, out var packet, ref size,
            (uint)Marshal.SizeOf<RawInputHeader>());
        if (read != (uint)Marshal.SizeOf<RawKeyboardInput>() || packet.Header.Type != 1
            || packet.Header.Size != read || packet.VirtualKey != 0x11 || packet.MakeCode == 0xFF)
            return false;
        stroke = new((packet.Flags & 2) != 0, (packet.Flags & 1) == 0);
        return true;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        RawInputDevice[] devices = [new() { UsagePage = 1, Usage = 6, Flags = 1, Target = 0 }];
        NativeMethods.RegisterRawInputDevices(devices, 1, (uint)Marshal.SizeOf<RawInputDevice>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDevice
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public nint Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public nint Device;
        public nuint WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboardInput
    {
        public RawInputHeader Header;
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VirtualKey;
        public uint Message;
        public uint ExtraInformation;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterRawInputDevices(
            [In] RawInputDevice[] devices, uint count, uint size);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint GetRawInputData(nint input, uint command,
            out RawKeyboardInput data, ref uint size, uint headerSize);
    }
}
