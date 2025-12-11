using System.Runtime.InteropServices;
using HaulCue.Core;

namespace HaulCue.App.Tests;

[Collection(DesktopFocusCollection.Name)]
public sealed class GlobalHotkeyWindowTests
{
    [Fact]
    public void Passive_control_input_dispatches_stop_and_preserves_a_newer_query()
    {
        var received = new List<HotkeyCommand>();
        var input = new TestControlInput();
        var time = 10;
        using (var window = new GlobalHotkeyWindow(HotkeyConfiguration.Defaults, received.Add,
            (_, _, _, _) => true, (_, _) => true, () => 0, _ => input, () => time))
        {
            input.Next = new(false, true);
            SendMessage(window.Handle, 0xFF, 1, 0);
            SendMessage(window.Handle, 0xFF, 1, 0); // held Ctrl, not another stop
            input.Next = new(false, false);
            SendMessage(window.Handle, 0xFF, 1, 0);
            time = 30;
            SendMessage(window.Handle, 0x312, 0x4843 + (int)HotkeyCommand.Speed, 0);
            time = 20; // raw Ctrl prefix was queued before WM_HOTKEY
            input.Next = new(true, true);
            SendMessage(window.Handle, 0xFF, 1, 0);
            time = 40;
            input.Next = new(true, false);
            SendMessage(window.Handle, 0xFF, 1, 0);
            time = 50;
            input.Next = new(true, true);
            SendMessage(window.Handle, 0xFF, 1, 0);
            Assert.Equal([HotkeyCommand.StopSpeech, HotkeyCommand.Speed, HotkeyCommand.StopSpeech], received);
        }
        Assert.True(input.Disposed);
    }

    [Fact]
    public void Failed_hotkey_registration_also_releases_passive_input()
    {
        var input = new TestControlInput();
        Assert.Throws<HotkeyConfigurationException>(() => new GlobalHotkeyWindow(
            HotkeyConfiguration.Defaults, _ => { }, (_, _, _, _) => false, (_, _) => true,
            () => 1409, _ => input));
        Assert.True(input.Disposed);
    }

    [Fact]
    public void All_commands_are_registered_dispatched_and_released_without_changing_focus()
    {
        var registrations = new List<(int Id, uint Modifiers, uint Key)>();
        var released = new List<int>();
        var received = new List<HotkeyCommand>();
        var foreground = GetForegroundWindow();
        var window = new GlobalHotkeyWindow(
            HotkeyConfiguration.Defaults, received.Add,
            (_, id, modifiers, key) => { registrations.Add((id, modifiers, key)); return true; },
            (_, id) => { released.Add(id); return true; }, () => 0);
        try
        {
            Assert.Equal(12, registrations.Count);
            Assert.All(registrations, registration => Assert.Equal(0x400Eu, registration.Modifiers));
            Assert.Equal("SUGNJFDVAKRZ", new string(registrations.Select(r => (char)r.Key).ToArray()));
            foreach (var registration in registrations)
                SendMessage(window.Handle, 0x312, registration.Id, 0);
            SendMessage(window.Handle, 0x312, 9999, 0);
            Assert.Equal(HotkeyConfiguration.Defaults.Select(b => b.Command), received);
            Assert.Equal(foreground, GetForegroundWindow());
        }
        finally
        {
            window.Dispose();
            window.Dispose();
        }

        Assert.Equal(registrations.Select(r => r.Id).Order(), released.Order());
        Assert.Equal(nint.Zero, window.Handle);
    }

    [Fact]
    public void Registration_failure_releases_earlier_keys_and_identifies_the_failed_command()
    {
        var registered = new List<int>();
        var released = new List<int>();

        var failure = Assert.Throws<HotkeyConfigurationException>(() => new GlobalHotkeyWindow(
            HotkeyConfiguration.Defaults, _ => { },
            (_, id, _, key) => { if (key == 'F') return false; registered.Add(id); return true; },
            (_, id) => { released.Add(id); return true; }, () => 1409));

        Assert.Equal("fuel", failure.CommandId);
        Assert.Equal("Ctrl+Shift+Windows+F", failure.Combination);
        Assert.Equal(1409, failure.NativeError);
        Assert.Equal(registered.Order(), released.Order());
        Assert.Equal(5, released.Count);
    }

    [Fact]
    public void Invalid_configuration_does_not_register_any_keys()
    {
        var bindings = HotkeyConfiguration.Defaults.ToArray();
        bindings[1] = bindings[1] with { Chord = bindings[0].Chord };
        var calls = 0;

        Assert.Throws<HotkeyConfigurationException>(() => new GlobalHotkeyWindow(
            bindings, _ => { }, (_, _, _, _) => { calls++; return true; }, (_, _) => true, () => 0));

        Assert.Equal(0, calls);
    }

    [Fact]
    public void Custom_json_chord_reaches_registration_and_dispatches_the_same_command()
    {
        var bindings = HotkeyConfiguration.Parse("""{"hotkeys":{"speed":"Ctrl+Alt+F8"}}""");
        int speedId = 0;
        HotkeyCommand? received = null;
        using var window = new GlobalHotkeyWindow(bindings, command => received = command,
            (_, id, modifiers, key) =>
            {
                if (key == 0x77) { Assert.Equal(0x4003u, modifiers); speedId = id; }
                return true;
            }, (_, _) => true, () => 0);

        SendMessage(window.Handle, 0x312, speedId, 0);

        Assert.Equal(HotkeyCommand.Speed, received);
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    private sealed class TestControlInput : IControlKeyInput
    {
        public ControlKeyStroke Next { get; set; }
        public bool Disposed { get; private set; }
        public bool TryRead(nint input, out ControlKeyStroke stroke)
        {
            stroke = Next;
            return true;
        }
        public void Dispose() => Disposed = true;
    }
}
