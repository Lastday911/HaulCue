namespace HaulCue.App.Tests;

// Uses the real Windows clipboard and puts its previous text back afterwards.
[Collection(DesktopFocusCollection.Name)]
public sealed class WindowsClipboardTests : IDisposable
{
    private readonly string? previous = ClipboardProbe.ReadText();

    [Theory]
    [InlineData("goto 1000.00;0.50;0.00;-1.5708;0")]
    [InlineData("Straße äöü €")]
    public void Text_arrives_on_the_clipboard_from_a_thread_without_a_window(string text)
    {
        var copied = false;
        var worker = new Thread(() => copied = WindowsClipboard.TrySetText(text));
        worker.SetApartmentState(ApartmentState.MTA);
        worker.Start();
        Assert.True(worker.Join(TimeSpan.FromSeconds(10)));

        Assert.True(copied);
        Assert.Equal(text, ClipboardProbe.ReadText());
    }

    [Fact]
    public void The_command_replaces_what_was_there_instead_of_adding_to_it()
    {
        Assert.True(WindowsClipboard.TrySetText("goto 1;2;3;0;0"));
        Assert.True(WindowsClipboard.TrySetText("goto 4;5;6;0;0"));

        Assert.Equal("goto 4;5;6;0;0", ClipboardProbe.ReadText());
    }

    [Fact]
    public void The_position_stays_out_of_clipboard_history_and_cloud_sync()
    {
        Assert.True(WindowsClipboard.TrySetText("goto 1000.00;0.50;0.00;-1.5708;0"));

        // Windows reads these formats; a zero keeps the entry local and unlisted.
        Assert.Equal(0, ClipboardProbe.ReadFlag("CanIncludeInClipboardHistory"));
        Assert.Equal(0, ClipboardProbe.ReadFlag("CanUploadToCloudClipboard"));
    }

    [Fact]
    public void A_copy_that_cannot_be_prepared_leaves_the_previous_content_in_place()
    {
        Assert.True(WindowsClipboard.TrySetText("vorher"));

        // Windows has no memory for the new text.
        Assert.False(WindowsClipboard.TrySetText("goto 1;2;3;0;0", (_, _) => 0));

        Assert.Equal("vorher", ClipboardProbe.ReadText());
    }

    [Fact]
    public void A_refused_copy_keeps_the_content_another_program_put_there()
    {
        Assert.True(WindowsClipboard.TrySetText("vorher"));
        using (ClipboardProbe.Hold())
        {
            Assert.False(WindowsClipboard.TrySetText("goto 1;2;3;0;0"));
        }

        Assert.Equal("vorher", ClipboardProbe.ReadText());
    }

    [Fact]
    public void While_another_program_holds_the_clipboard_the_copy_gives_up_without_hanging()
    {
        using var holder = ClipboardProbe.Hold();
        var started = System.Diagnostics.Stopwatch.StartNew();

        Assert.False(WindowsClipboard.TrySetText("goto 1;2;3;0;0"));

        Assert.True(started.Elapsed < TimeSpan.FromSeconds(2), started.Elapsed.ToString());
    }

    public void Dispose()
    {
        if (previous is not null) WindowsClipboard.TrySetText(previous);
    }
}
