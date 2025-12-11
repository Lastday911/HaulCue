using System.Text;

namespace HaulCue.App;

internal static class ConfigurationMigration
{
    // The optional adapter is the filesystem rename boundary, including editor races in tests.
    public static void Commit(string path, byte[] original, string migrated, Action<string, string>? moveFile = null)
    {
        moveFile ??= File.Move;
        var token = Guid.NewGuid().ToString("N");
        var temporary = path + "." + token + ".tmp";
        var claimed = path + ".migration-original";
        var ownsOriginal = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(migrated));
                stream.Flush(flushToDisk: true);
            }
            // Claim, then validate the actual file moved, not a stale pre-rename read.
            moveFile(path, claimed);
            ownsOriginal = true;
            using (var stream = new FileStream(claimed, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if ((File.GetAttributes(claimed) & FileAttributes.ReadOnly) != 0)
                    throw new UnauthorizedAccessException("Configuration is read-only.");
                if (stream.Length != original.Length) throw new IOException("Configuration changed during migration.");
                var actual = new byte[original.Length];
                stream.ReadExactly(actual);
                if (!actual.AsSpan().SequenceEqual(original)) throw new IOException("Configuration changed during migration.");
                // Never overwrite a competing editor save. A crash leaves a recognizable recovery original.
                moveFile(temporary, path);
            }
            moveFile(claimed, path + "." + token + ".bak");
            ownsOriginal = false;
        }
        catch
        {
            if (ownsOriginal && !File.Exists(path))
            {
                try { moveFile(claimed, path); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            throw;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
