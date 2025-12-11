using System.Text;

namespace HaulCue.App.Tests;

public sealed class ConfigurationMigrationTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-migration-" + Guid.NewGuid());

    [Fact]
    public void Editor_save_during_migration_is_never_overwritten_even_when_invalid()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "config.json");
        const string original = "{}";
        const string edited = "{invalid editor save";
        File.WriteAllText(path, original);
        Assert.Throws<IOException>(() => ConfigurationMigration.Commit(path, Encoding.UTF8.GetBytes(original),
            "{\"schemaVersion\":1}", (source, destination) =>
            {
                if (source.EndsWith(".tmp", StringComparison.Ordinal)) File.WriteAllText(path, edited);
                File.Move(source, destination);
            }));
        Assert.Equal(edited, File.ReadAllText(path));
        Assert.Equal(original, File.ReadAllText(path + ".migration-original"));
    }

    [Fact]
    public void Editor_save_before_original_claim_is_restored_without_migration()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "config.json");
        const string edited = "{\"units\":\"broken\"}";
        File.WriteAllText(path, "{}");
        Assert.Throws<IOException>(() => ConfigurationMigration.Commit(path, Encoding.UTF8.GetBytes("{}"),
            "{\"schemaVersion\":1}", (source, destination) =>
            {
                if (source == path) File.WriteAllText(path, edited);
                File.Move(source, destination);
            }));
        Assert.Equal(edited, File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        Assert.False(File.Exists(path + ".migration-original"));
    }

    [Fact]
    public void Interrupted_migration_never_creates_defaults_over_the_recoverable_original()
    {
        Directory.CreateDirectory(directory);
        var originalPath = Path.Combine(directory, "config.json.migration-original");
        File.WriteAllText(originalPath, "{\"language\":\"en\"}");
        var loaded = ConfigurationFile.Load(directory);
        Assert.True(loaded.Result.IsFatal);
        Assert.False(File.Exists(loaded.Path));
        Assert.Contains("migration-original", loaded.Result.Errors[0].Reason);
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
