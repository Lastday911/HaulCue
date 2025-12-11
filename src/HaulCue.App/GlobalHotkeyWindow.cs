using System.Runtime.InteropServices;
using HaulCue.Core;

namespace HaulCue.App;

internal sealed class GlobalHotkeyWindow : NativeWindow, IDisposable
{
    internal delegate bool RegisterHotkey(
        IntPtr window,
        int id,
        uint modifiers,
        uint virtualKey);

    internal delegate bool UnregisterHotkey(IntPtr window, int id);

    private const int FirstHotkeyId = 0x4843;
    private const int WmHotkey = 0x0312;
    private const uint ModifierNoRepeat = 0x4000;
    private static readonly IntPtr HwndMessage = new(-3);

    private readonly Action<HotkeyCommand> onHotkeyPressed;
    private readonly UnregisterHotkey unregisterHotkey;
    private readonly Dictionary<int, HotkeyCommand> registered = [];
    private readonly ControlKeyStopGesture controlGesture = new();
    private readonly Func<int> getMessageTime;
    private readonly IControlKeyInput? controlInput;
    private bool disposed;

    internal GlobalHotkeyWindow(IReadOnlyList<HotkeyBinding> bindings, Action<HotkeyCommand> onHotkeyPressed)
        : this(
            bindings,
            onHotkeyPressed,
            NativeMethods.RegisterHotKey,
            NativeMethods.UnregisterHotKey,
            Marshal.GetLastWin32Error,
            window => new RawControlKeyboard(window))
    {
    }

    internal GlobalHotkeyWindow(
        IReadOnlyList<HotkeyBinding> bindings,
        Action<HotkeyCommand> onHotkeyPressed,
        RegisterHotkey registerHotkey,
        UnregisterHotkey unregisterHotkey,
        Func<int> getLastWin32Error,
        Func<nint, IControlKeyInput>? createControlInput = null,
        Func<int>? getMessageTime = null)
    {
        ArgumentNullException.ThrowIfNull(onHotkeyPressed);
        ArgumentNullException.ThrowIfNull(registerHotkey);
        ArgumentNullException.ThrowIfNull(unregisterHotkey);
        ArgumentNullException.ThrowIfNull(getLastWin32Error);
        ArgumentNullException.ThrowIfNull(bindings);
        var copiedBindings = bindings.ToArray();
        HotkeyConfiguration.Validate(copiedBindings);
        this.onHotkeyPressed = onHotkeyPressed;
        this.unregisterHotkey = unregisterHotkey;
        this.getMessageTime = getMessageTime ?? NativeMethods.GetMessageTime;
        CreateHandle(new CreateParams
        {
            Caption = "HaulCue global hotkey",
            Parent = HwndMessage,
        });

        try
        {
            controlInput = createControlInput?.Invoke(Handle);
            foreach (var binding in copiedBindings)
            {
                var id = FirstHotkeyId + (int)binding.Command;
                if (!registerHotkey(Handle, id, binding.Chord.Modifiers | ModifierNoRepeat, binding.Chord.VirtualKey))
                {
                    var error = getLastWin32Error();
                    throw new HotkeyConfigurationException(HotkeyFailureKind.RegistrationFailed,
                        HotkeyConfiguration.Definitions.Single(d => d.Command == binding.Command).Id,
                        binding.Chord.ToString(), nativeError: error);
                }
                registered.Add(id, binding.Command);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Asks Windows whether a combination can be registered, and releases it again at once.</summary>
    public static bool IsFree(HotkeyChord chord)
    {
        const int ProbeId = 0x4842;
        if (!NativeMethods.RegisterHotKey(IntPtr.Zero, ProbeId, chord.Modifiers | ModifierNoRepeat, chord.VirtualKey)) return false;
        NativeMethods.UnregisterHotKey(IntPtr.Zero, ProbeId);
        return true;
    }

    protected override void WndProc(ref Message message)
    {
        if (!disposed && message.Msg == WmHotkey && registered.TryGetValue((int)message.WParam, out var command))
        {
            controlGesture.QueryReceived(getMessageTime());
            onHotkeyPressed(command);
        }
        else if (!disposed && message.Msg == 0xFF && controlInput is not null
            && controlInput.TryRead(message.LParam, out var stroke)
            && controlGesture.Observe(stroke, getMessageTime()))
        {
            onHotkeyPressed(HotkeyCommand.StopSpeech);
        }

        // DefWindowProc must also perform WM_INPUT cleanup; never consume game input.
        base.WndProc(ref message);
    }

    public void ResetControlGesture() => controlGesture.Reset();

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        try
        {
            foreach (var id in registered.Keys)
                unregisterHotkey(Handle, id);
        }
        finally
        {
            controlInput?.Dispose();
            registered.Clear();
            DestroyHandle();
        }
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern int GetMessageTime();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(
            IntPtr window,
            int id,
            uint modifiers,
            uint virtualKey);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr window, int id);
    }
}
