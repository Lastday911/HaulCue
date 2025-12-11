namespace HaulCue.App.Tests;

/// <summary>
/// Serializes every test class that shows a window or asserts on the desktop-wide
/// foreground window. The foreground window is shared process-external state, so
/// xUnit's default per-class parallelism lets one class show a window while another
/// asserts that focus did not move.
/// </summary>
[CollectionDefinition(Name)]
public sealed class DesktopFocusCollection
{
    public const string Name = "Desktop focus";
}
