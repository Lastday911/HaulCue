namespace HaulCue.App;

/// <summary>The icon of the window, the notification area and the program file.</summary>
internal static class ApplicationIcon
{
    public static Icon Value { get; } = Load();

    private static Icon Load()
    {
        using var stream = typeof(ApplicationIcon).Assembly.GetManifestResourceStream("HaulCue.ico")!;
        return new(stream);
    }
}
