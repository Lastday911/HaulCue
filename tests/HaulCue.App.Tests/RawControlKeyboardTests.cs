using System.Runtime.InteropServices;

namespace HaulCue.App.Tests;

[Collection(DesktopFocusCollection.Name)]
public sealed class RawControlKeyboardTests
{
    [Fact]
    public void Real_passive_registration_is_released_without_activating_a_window()
    {
        var foreground = GetForegroundWindow();
        var window = new System.Windows.Forms.NativeWindow();
        window.CreateHandle(new System.Windows.Forms.CreateParams { Parent = new nint(-3) });
        try
        {
            using var input = new RawControlKeyboard(window.Handle);
            Assert.False(input.TryRead(0, out _));
            Assert.Equal(foreground, GetForegroundWindow());
            input.Dispose();
            Assert.False(input.TryRead(0, out _));
        }
        finally { window.DestroyHandle(); }
        Assert.Equal(foreground, GetForegroundWindow());
    }

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
}
