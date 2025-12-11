using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace HaulCue.App.Tests;

public sealed class WindowsProcessImagePathTests
{
    [Fact]
    public void Executable_identity_is_readable_without_module_or_memory_access()
    {
        var executable = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        info.ArgumentList.Add("/d");
        info.ArgumentList.Add("/c");
        info.ArgumentList.Add("pause");
        using var child = Process.Start(info)!;
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            // Restrict only our disposable child, never NVDA or another user's process.
            var sddl = $"D:(D;;0x0410;;;WD)(A;;GA;;;{identity.User!.Value})";
            if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, 1, out var descriptor, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                if (!SetKernelObjectSecurity(child.SafeHandle, 4, descriptor))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { LocalFree(descriptor); }

            Assert.Equal(executable, WindowsProcessImagePath.Read(child.Id), ignoreCase: true);
        }
        finally
        {
            // The original CreateProcess handle keeps the cleanup rights acquired before restriction.
            if (!child.HasExited) child.Kill();
            Assert.True(child.WaitForExit(5000));
        }
    }

    [DllImport("advapi32.dll", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string text, uint revision, out nint descriptor, out uint size);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKernelObjectSecurity(SafeProcessHandle handle, uint information, nint descriptor);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
