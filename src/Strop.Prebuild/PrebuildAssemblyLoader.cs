using System.Reflection;
using System.Runtime.Loader;

namespace Strop.Prebuild;

/// <summary>
/// Collectible <see cref="AssemblyLoadContext"/> that shares Strop and BCL/framework assemblies
/// with the default context (preserving <see cref="IStropDataLoader"/> type identity)
/// while resolving project-specific NuGet dependencies from MSBuild's reference paths.
/// </summary>
internal sealed class PrebuildAssemblyLoadContext : AssemblyLoadContext
{
    private readonly Dictionary<string, string> _referenceMap;
    private readonly Dictionary<string, string> _runtimeManaged = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _runtimeNative = new(StringComparer.OrdinalIgnoreCase);

    public PrebuildAssemblyLoadContext(IEnumerable<string> referencePaths, IEnumerable<string>? runtimeAssets = null)
        : base(isCollectible: true)
    {
        foreach (var asset in runtimeAssets ?? [])
        {
            if (string.IsNullOrWhiteSpace(asset) || !File.Exists(asset))
            {
                continue;
            }

            var ext = Path.GetExtension(asset);
            if (ext.Equals(".dll", StringComparison.OrdinalIgnoreCase) && IsManaged(asset))
            {
                _runtimeManaged.TryAdd(Path.GetFileNameWithoutExtension(asset), asset);
            }
            else if (ext is ".dll" or ".so" or ".dylib")
            {
                // Native libraries: key by file name (e.g. libe_sqlite3.dylib); prefer the RID matching this process.
                var name = Path.GetFileName(asset);
                if (!_runtimeNative.TryGetValue(name, out var existing) || MatchesRuntime(asset) && !MatchesRuntime(existing))
                {
                    _runtimeNative[name] = asset;
                }
            }
        }

        _referenceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in referencePaths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                continue;
            }

            var simpleName = Path.GetFileNameWithoutExtension(path);
            _referenceMap.TryAdd(simpleName, path);
        }
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var simpleName = assemblyName.Name;
        if (string.IsNullOrEmpty(simpleName))
        {
            return null;
        }

        // Delegate shared runtime/Strop/dependency assemblies already loaded in Default context
        // so interface contracts (IStropDataLoader, MarkdownDocument<T>, etc.) share identical types.
        foreach (var loaded in Default.Assemblies)
        {
            if (string.Equals(loaded.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase))
            {
                return loaded;
            }
        }

        // Shared framework assemblies (Microsoft.Extensions.* DI, Configuration, Options, Logging, Hosting)
        // may not be loaded yet; resolve them from the default context so IServiceCollection, IConfiguration
        // etc. keep a single identity between the prebuild host and user Data code.
        try
        {
            return Default.LoadFromAssemblyName(assemblyName);
        }
        catch (Exception ex) when (ex is FileNotFoundException or FileLoadException or BadImageFormatException)
        {
            // Not part of the host: fall through to the project's own assets.
        }

        if (_runtimeManaged.TryGetValue(simpleName, out var runtimePath))
        {
            return LoadFromAssemblyPath(runtimePath);
        }

        if (_referenceMap.TryGetValue(simpleName, out var refPath) && File.Exists(refPath))
        {
            // Avoid loading reference-only assemblies (ref/...) if an implementation assembly exists alongside the app.
            var baseDirCandidate = Path.Combine(AppContext.BaseDirectory, $"{simpleName}.dll");
            if (File.Exists(baseDirCandidate))
            {
                return LoadFromAssemblyPath(baseDirCandidate);
            }

            if (!IsReferenceAssemblyPath(refPath))
            {
                return LoadFromAssemblyPath(refPath);
            }
        }

        return null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        foreach (var candidate in NativeNameCandidates(unmanagedDllName))
        {
            if (_runtimeNative.TryGetValue(candidate, out var path))
            {
                return LoadUnmanagedDllFromPath(path);
            }
        }

        return IntPtr.Zero;
    }

    private static IEnumerable<string> NativeNameCandidates(string name)
    {
        yield return name;
        var prefix = OperatingSystem.IsWindows() ? "" : "lib";
        var ext = OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";
        yield return prefix + name + ext;
        yield return name + ext;
    }

    private static bool IsManaged(string path)
    {
        try
        {
            _ = AssemblyName.GetAssemblyName(path);
            return true;
        }
        catch (BadImageFormatException)
        {
            return false;
        }
    }

    private static bool MatchesRuntime(string path)
        => path.Contains(System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, StringComparison.OrdinalIgnoreCase)
           || path.Contains($"{(OperatingSystem.IsMacOS() ? "osx" : OperatingSystem.IsWindows() ? "win" : "linux")}-{System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}", StringComparison.OrdinalIgnoreCase);

    private static bool IsReferenceAssemblyPath(string path)
        => path.Contains($"{Path.DirectorySeparatorChar}ref{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
           || path.Contains("/ref/", StringComparison.OrdinalIgnoreCase);
}
