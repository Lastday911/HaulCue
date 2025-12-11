namespace HaulCue.App.Tests;

public sealed class SingleInstanceTests
{
    [Fact]
    public void Independent_process_cannot_create_a_second_instance_mutex()
    {
        var name = @"Local\HaulCue-child-test-" + Guid.NewGuid().ToString("N");
        using var first = SingleInstanceLease.TryAcquire(name);
        Assert.NotNull(first);
        var script = "$created = $false; $m = [System.Threading.Mutex]::new($false, '" + name
            + "', [ref]$created); $m.Dispose(); if ($created) { exit 17 }; exit 0";
        var info = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell", "v1.0", "powershell.exe"))
        { UseShellExecute = false, CreateNoWindow = true };
        info.ArgumentList.Add("-NoProfile");
        info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-EncodedCommand");
        info.ArgumentList.Add(Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script)));
        using var child = System.Diagnostics.Process.Start(info)!;
        try { Assert.True(child.WaitForExit(10000)); Assert.Equal(0, child.ExitCode); }
        finally { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } }
    }

    [Fact]
    public void Second_instance_is_rejected_and_notifies_owner_without_starting_another_application()
    {
        var name = @"Local\HaulCue-test-" + Guid.NewGuid().ToString("N");
        using (var first = SingleInstanceLease.TryAcquire(name))
        {
            Assert.NotNull(first);
            Assert.False(first.ConsumeDuplicateNotice());
            using var second = SingleInstanceLease.TryAcquire(name);
            Assert.Null(second);
            Assert.True(first.ConsumeDuplicateNotice());
            Assert.False(first.ConsumeDuplicateNotice());
        }
        using var next = SingleInstanceLease.TryAcquire(name);
        Assert.NotNull(next);
    }
}
