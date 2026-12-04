namespace Bevel.BuildTasks;

/// <summary>
///     Finds the <c>dotnet</c> executable without a shell and without ever falling back to a bare <c>dotnet</c> name
///     (which would let the OS search the working directory or an unvetted PATH). Order: DOTNET_HOST_PATH (set by the .NET SDK
///     for the MSBuild it runs; must be absolute and exist), DOTNET_ROOT (absolute), absolute PATH entries, then well-known
///     install locations. Empty or relative PATH entries are ignored: they resolve against the project directory, which can be
///     an untrusted checkout holding a rogue 'dotnet'. Returns null when nothing is found; the task then reports BEVEL126.
/// </summary>
internal static class DotnetHost
{
    public static string? Resolve(Func<string, string?> getEnv, Func<string, bool> fileExists, bool windows)
    {
        var exe = windows ? "dotnet.exe" : "dotnet";

        var host = getEnv("DOTNET_HOST_PATH");
        if (!string.IsNullOrWhiteSpace(host) && Path.IsPathRooted(host) && fileExists(host!)) return host;

        var root = getEnv("DOTNET_ROOT");
        if (!string.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root))
        {
            var candidate = Path.Combine(root!, exe);
            if (fileExists(candidate)) return candidate;
        }

        var path = getEnv("PATH");
        if (!string.IsNullOrEmpty(path))
            foreach (var dir in path!.Split(Path.PathSeparator))
            {
                var d = dir.Trim().Trim('"');
                if (d.Length == 0 || !Path.IsPathRooted(d)) continue;
                var candidate = Path.Combine(d, exe);
                if (fileExists(candidate)) return candidate;
            }

        foreach (var candidate in WellKnownLocations(getEnv, windows))
            if (Path.IsPathRooted(candidate) && fileExists(candidate))
                return candidate;

        return null;
    }

    internal static IEnumerable<string> WellKnownLocations(Func<string, string?> getEnv, bool windows)
    {
        if (windows)
        {
            foreach (var v in new[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" })
            {
                var pf = getEnv(v);
                if (!string.IsNullOrWhiteSpace(pf)) yield return Path.Combine(pf!, "dotnet", "dotnet.exe");
            }

            yield break;
        }

        yield return "/usr/local/share/dotnet/dotnet"; // macOS pkg installer, some Linux
        yield return "/opt/homebrew/bin/dotnet"; // Homebrew (Apple silicon)
        yield return "/opt/homebrew/opt/dotnet/libexec/dotnet";
        yield return "/usr/local/bin/dotnet"; // Homebrew (Intel)
        yield return "/usr/share/dotnet/dotnet";
        yield return "/usr/lib/dotnet/dotnet";
        yield return "/usr/lib64/dotnet/dotnet";
        var home = getEnv("HOME");
        if (!string.IsNullOrWhiteSpace(home)) yield return Path.Combine(home!, ".dotnet", "dotnet");
    }
}
