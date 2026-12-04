using System.Runtime.InteropServices;

namespace Bevel.Pagefind.Internal;

/// <summary>Environment access for the resolver, abstracted so tests need no process-wide state.</summary>
internal interface IPagefindEnvironment
{
    string? Get(string name);

    /// <summary>Runtime identifier of this machine (<c>osx-arm64</c>…), or <c>null</c> when unsupported.</summary>
    string? Rid { get; }

    /// <summary>Per-user default cache root.</summary>
    string DefaultCacheDirectory { get; }
}

internal sealed class SystemPagefindEnvironment : IPagefindEnvironment
{
    public string? Get(string name) => Environment.GetEnvironmentVariable(name);

    public string? Rid => PagefindAssets.TryGetRid(
        OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsLinux() ? "linux" : "",
        RuntimeInformation.OSArchitecture);

    public string DefaultCacheDirectory
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "bevel", "pagefind");
            var home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrEmpty(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (OperatingSystem.IsMacOS()) return Path.Combine(home, "Library", "Caches", "bevel", "pagefind");
            var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            return Path.Combine(!string.IsNullOrEmpty(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".cache"), "bevel", "pagefind");
        }
    }
}
