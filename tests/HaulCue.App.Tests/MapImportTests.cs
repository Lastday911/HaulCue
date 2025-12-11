using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class MapImportTests
{
    // An always present console program: 0 without arguments, 1 with unknown ones.
    private static readonly string Program = Path.Combine(Environment.SystemDirectory, "whoami.exe");

    [Fact]
    public async Task Missing_program_is_reported_and_starts_nothing()
    {
        var import = new MapImport("MapImport/HaulCue.MapImport.exe", Path.GetTempPath());
        Assert.False(import.IsAvailable);
        Assert.Equal(MapImportResult.CouldNotStart, await import.RunAsync(CancellationToken.None));
        Assert.False(import.IsRunning);
    }

    [Fact]
    public async Task Exit_code_of_the_separate_program_decides_the_result()
    {
        Assert.Equal(MapImportResult.Succeeded, await new MapImport(Program, "C:\\").RunAsync(CancellationToken.None));
        Assert.Equal(MapImportResult.Failed, await new MapImport(Program, "C:\\", "C:\\map").RunAsync(CancellationToken.None));
    }

    [Theory]
    [InlineData(OutputLanguage.German)]
    [InlineData(OutputLanguage.English)]
    public void Every_result_has_its_own_message(OutputLanguage language)
    {
        var texts = Enum.GetValues<MapImportResult>().Select(x => MapImport.Describe(x, language)).ToArray();
        Assert.Equal(texts.Length, texts.Distinct().Count());
    }
}
