using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App.Tests;

public sealed class ApplicationStorageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "HaulCue-storage-" + Guid.NewGuid());

    [Fact]
    public void Portable_flag_keeps_all_application_data_beside_exe_and_prepares_writable_folders()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "portable.flag"), "");
        var storage = ApplicationStorage.Prepare(root);
        Assert.Equal(Path.Combine(root, "data"), storage.Root);
        Assert.Equal(Path.Combine(root, "data", "logs"), storage.Logs);
        Assert.Equal(Path.Combine(root, "data", "crashes"), storage.Crashes);
        Assert.Equal(Path.Combine(root, "data", "diagnostics"), storage.Diagnostics);
        Assert.True(Directory.Exists(storage.Diagnostics));
        Assert.True(ConfigurationFile.Load(storage.Root).Created);
        Assert.Empty(Directory.GetFiles(storage.Root, "*.probe", SearchOption.AllDirectories));
    }

    public void Dispose() { if (Directory.Exists(root)) Directory.Delete(root, true); }

    [Fact]
    public void Standard_mode_uses_user_local_data_not_current_directory()
    {
        var local = Path.Combine(root, "local");
        var storage = ApplicationStorage.Prepare(Path.Combine(root, "app"), local);
        Assert.Equal(Path.Combine(local, "HaulCue"), storage.Root);
        Assert.True(Directory.Exists(storage.Logs));
    }

    [Fact]
    public void Blocked_portable_folder_never_falls_back_to_standard_data()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "portable.flag"), "");
        File.WriteAllText(Path.Combine(root, "data"), "obstruction");
        var local = Path.Combine(root, "unused-local");
        Assert.Throws<IOException>(() => ApplicationStorage.Prepare(root, local));
        Assert.False(Directory.Exists(local));
        Assert.Equal("obstruction", File.ReadAllText(Path.Combine(root, "data")));
    }

    [Fact]
    public async Task Plugin_failure_state_and_logs_follow_selected_portable_storage()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "portable.flag"), "");
        var storage = ApplicationStorage.Prepare(root);
        var store = new FilePluginFailureStore(storage.Root, logDirectory: storage.Logs);
        var record = new PluginFailureRecord(new(TelemetryConnectionFailureKind.IncompatibleProtocol,
            new(1, 0), new(2, 0)), ConfiguredLanguage.English, DateTimeOffset.Parse("2026-09-06T10:00:00Z"));
        await store.SaveAsync(record);
        Assert.Equal(record, await new FilePluginFailureStore(storage.Root, logDirectory: storage.Logs).LoadPendingAsync());
        Assert.Single(Directory.GetFiles(storage.Logs, "*.jsonl"));
        Assert.Empty(Directory.GetFiles(storage.Root, "*.jsonl"));
    }
}
