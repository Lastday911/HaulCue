using System.Reflection;

namespace HaulCue.App;

internal static class BuildIdentity
{
    // Compiled into this binary; never read from a replaceable sidecar or user settings.
    public static string Version { get; } = typeof(BuildIdentity).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
}
