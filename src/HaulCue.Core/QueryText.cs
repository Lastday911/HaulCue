namespace HaulCue.Core;

internal sealed class QueryText(OutputLanguage language, bool omitUnavailable)
{
    public string Word(string german, string english) => language == OutputLanguage.English ? english : german;

    public string Field(string german, string english, string? value) => value is null && omitUnavailable
        ? "" : Word(german, english) + " " + (value ?? Word("nicht verfügbar", "unavailable")) + ".";

    public string Value(string? value, string germanMissing, string englishMissing) => value is null
        ? (omitUnavailable ? "" : Word(germanMissing, englishMissing) + ".") : Sentence(value);

    public static string Sentence(string? value) => value is null ? "" : value + ".";

    public static string Join(params string[] parts) => string.Join(" ", parts.Where(part => part.Length > 0));

    public static string Section(string heading, string content) => content.Length == 0 ? "" : heading + " " + content;
}
