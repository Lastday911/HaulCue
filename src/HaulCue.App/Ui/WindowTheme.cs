namespace HaulCue.App;

/// <summary>
/// Colours and type of the main window. The blue navigation panel and Bahnschrift
/// (DIN 1451) quote the German motorway sign; everything else stays quiet.
/// High contrast always wins and uses the colours chosen in Windows.
/// </summary>
internal static class WindowTheme
{
    private static bool HighContrast => SystemInformation.HighContrast;
    private static bool Dark => Application.IsDarkModeEnabled;

    public static bool UsesSystemColors => HighContrast;
    public static Color Sign => Pick(SystemColors.Window, 0x0B4EA2, 0x0A3A78);
    public static Color SignText => Pick(SystemColors.WindowText, 0xFFFFFF, 0xFFFFFF);
    public static Color SignSelected => Pick(SystemColors.Highlight, 0xFFFFFF, 0xFFFFFF);
    public static Color SignSelectedText => Pick(SystemColors.HighlightText, 0x0B4EA2, 0x0A3A78);
    public static Color Page => Pick(SystemColors.Window, 0xF3F5F8, 0x171B20);
    public static Color Field => Pick(SystemColors.Window, 0xFFFFFF, 0x20262D);
    public static Color Ink => Pick(SystemColors.WindowText, 0x17212B, 0xE9EDF2);
    public static Color Muted => Pick(SystemColors.WindowText, 0x55616E, 0xABB6C2);
    /// <summary>Hairlines that only group things.</summary>
    public static Color Line => Pick(SystemColors.WindowText, 0xDCE1E8, 0x333C46);
    /// <summary>Outlines of things to click or type in.</summary>
    public static Color Edge => Pick(SystemColors.WindowText, 0xB3BDC9, 0x4E5A67);
    public static Color Hover => Pick(SystemColors.Window, 0xEAF1FB, 0x2B343E);
    public static Color Pressed => Pick(SystemColors.Window, 0xD6E4F7, 0x35414E);
    public static Color Accent => Pick(SystemColors.Highlight, 0x0B4EA2, 0x7FB2F0);
    /// <summary>Icons on the page: the blue of the sign, or the plain text colour in high contrast.</summary>
    public static Color Symbol => Pick(SystemColors.WindowText, 0x0B4EA2, 0x7FB2F0);
    public static Color AccentHover => Pick(SystemColors.Highlight, 0x0A4590, 0x97C1F5);
    public static Color AccentPressed => Pick(SystemColors.Highlight, 0x08397A, 0x6AA0E2);
    public static Color AccentText => Pick(SystemColors.HighlightText, 0xFFFFFF, 0x10161D);
    public static Color Good => Pick(SystemColors.WindowText, 0x1E7B4F, 0x5CC592);
    public static Color Waiting => Pick(SystemColors.WindowText, 0x9A6100, 0xE2AC4B);
    public static Color Bad => Pick(SystemColors.WindowText, 0xB3261E, 0xF08A83);

    public static Font Body { get; } = new("Segoe UI", 10F);
    public static Font Small { get; } = new("Segoe UI", 8.75F);
    public static Font Strong { get; } = new("Segoe UI Semibold", 10F);
    public static Font Navigation { get; } = new("Bahnschrift", 12.5F);
    public static Font Section { get; } = new("Bahnschrift", 12.5F);
    public static Font Headline { get; } = new("Bahnschrift", 16F);
    public static Font Title { get; } = new("Bahnschrift", 21F);

    private static Color Pick(Color highContrast, int light, int dark) =>
        HighContrast ? highContrast : Color.FromArgb(unchecked((int)0xFF000000) | (Dark ? dark : light));
}

/// <summary>Visible and spoken text in the language chosen at startup.</summary>
internal sealed record WindowText(HaulCue.Core.OutputLanguage Language)
{
    public string this[string german, string english] => Language == HaulCue.Core.OutputLanguage.English ? english : german;
}
