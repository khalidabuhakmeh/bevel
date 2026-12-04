namespace Bevel;

/// <summary>Guards the export output directory and file paths (destructive clean, traversal, symlinks).</summary>
internal static class BevelOutputSafety
{
    private static StringComparison Comparison =>
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "";
        while (full.Length > root.Length &&
               (full.EndsWith(Path.DirectorySeparatorChar) || full.EndsWith(Path.AltDirectorySeparatorChar)))
            full = full[..^1];
        return full;
    }

    public static bool SamePath(string a, string b)
    {
        return string.Equals(Normalize(a), Normalize(b), Comparison);
    }

    /// <summary>True when <paramref name="path" /> equals <paramref name="ancestor" /> or lies below it (separator-delimited).</summary>
    public static bool IsSameOrUnder(string ancestor, string path)
    {
        var a = Normalize(ancestor);
        var p = Normalize(path);
        if (string.Equals(a, p, Comparison)) return true;
        var prefix = a.EndsWith(Path.DirectorySeparatorChar) ? a : a + Path.DirectorySeparatorChar;
        return p.StartsWith(prefix, Comparison);
    }

    /// <summary>
    ///     The physical location of <paramref name="path" />: every existing component that is a symbolic link or
    ///     reparse point is replaced by its target (recursively); components that do not exist yet are kept as is.
    /// </summary>
    public static string ResolvePhysical(string path, int depth = 0)
    {
        var full = Normalize(path);
        var root = Path.GetPathRoot(full) ?? "";
        var current = root;
        foreach (var segment in full[root.Length..].Split(
                     [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current) && !File.Exists(current)) continue;
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget is null && !info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                if (depth > 32)
                    throw new InvalidOperationException($"Too many levels of symbolic links resolving '{path}'.");
                var target = info.ResolveLinkTarget(true);
                if (target is not null) current = ResolvePhysical(target.FullName, depth + 1);
            }
            catch (IOException)
            {
                // unresolvable link: keep the lexical component; the destination checks still apply
            }
        }

        return Normalize(current);
    }

    public static bool IsLink(string path)
    {
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        return info.Exists && (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint));
    }

    /// <summary>
    ///     Throws when the output directory is somewhere Bevel must never write to or clean. Call before touching the
    ///     disk.
    /// </summary>
    public static void EnsureSafeOutputDirectory(string target, string contentRoot, IEnumerable<string> webRoots,
        bool isWebRoot)
    {
        var full = Normalize(target);

        string Refuse(string why)
        {
            return
                $"Bevel refuses to export into '{full}': {why}. Choose a dedicated output directory (BevelOptions.OutputPath) or omit it to export into wwwroot.";
        }

        if (Directory.Exists(full) && IsLink(full))
            throw new InvalidOperationException(Refuse("it is a symbolic link"));

        // A linked ancestor can make a lexically distant directory physically live inside a protected one.
        var physical = ResolvePhysical(full);
        var linkedAncestor = !string.Equals(physical, full, Comparison);
        if (linkedAncestor && !isWebRoot)
        {
            foreach (var web in webRoots)
                if (IsSameOrUnder(ResolvePhysical(web), physical) || IsSameOrUnder(physical, ResolvePhysical(web)))
                    throw new InvalidOperationException(Refuse(
                        $"it resolves through a symbolic link to '{physical}', which is the web root or static assets directory (or one of their parents or children)"));
            if (IsSameOrUnder(physical, ResolvePhysical(contentRoot)))
                throw new InvalidOperationException(Refuse(
                    $"it resolves through a symbolic link to '{physical}', the application content root (or one of its parents)"));
            var homePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(homePath) && IsSameOrUnder(physical, ResolvePhysical(homePath)))
                throw new InvalidOperationException(Refuse(
                    $"it resolves through a symbolic link to '{physical}', your home directory (or one of its parents)"));
        }

        // The web root is the supported default and is managed through the manifest; the rules below guard custom directories.
        if (isWebRoot) return;

        if (Path.GetPathRoot(full) is { } r && SamePath(r, full))
            throw new InvalidOperationException(Refuse("it is a filesystem root"));

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(home) && IsSameOrUnder(full, home))
            throw new InvalidOperationException(Refuse("it is your home directory (or one of its parents)"));

        if (IsSameOrUnder(full, contentRoot))
            throw new InvalidOperationException(Refuse("it is the application content root (or one of its parents)"));

        foreach (var web in webRoots)
            if (IsSameOrUnder(full, web))
                throw new InvalidOperationException(
                    Refuse("it is the web root or static assets directory (or one of their parents)"));

        if (Directory.Exists(full))
        {
            var markers = new[] { "*.csproj", "*.sln", "*.slnx" };
            if (markers.Any(m => Directory.EnumerateFileSystemEntries(full, m).Any()) ||
                Directory.EnumerateFileSystemEntries(full, ".git").Any())
                throw new InvalidOperationException(Refuse("it contains a project, solution or .git entry"));
        }
    }

    /// <summary>Throws unless <paramref name="file" /> is strictly inside <paramref name="root" />.</summary>
    public static void EnsureContained(string root, string file, string route)
    {
        var f = Normalize(file);
        if (SamePath(root, f) || !IsSameOrUnder(root, f))
            throw new InvalidOperationException(
                $"Route '{route}' resolves to '{f}', which is outside the output directory '{Normalize(root)}'.");
    }

    /// <summary>
    ///     Throws if any existing directory between <paramref name="root" /> and the file's directory (or the file
    ///     itself) is a link.
    /// </summary>
    public static void EnsureNoLinks(string root, string file, string route)
    {
        var rootFull = Normalize(root);
        var current = Normalize(Path.GetDirectoryName(file)!);
        var chain = new Stack<string>();
        while (!SamePath(current, rootFull) && IsSameOrUnder(rootFull, current))
        {
            chain.Push(current);
            current = Normalize(Path.GetDirectoryName(current)!);
        }

        foreach (var dir in chain)
            if (Directory.Exists(dir) && IsLink(dir))
                throw new InvalidOperationException(
                    $"Route '{route}' would write through the symbolic link '{dir}' inside the output directory; refusing.");

        if (File.Exists(file) && IsLink(file))
            throw new InvalidOperationException(
                $"Route '{route}' would overwrite the symbolic link '{file}'; refusing.");
    }

    /// <summary>True when the file or one of its directories below <paramref name="root" /> is a link.</summary>
    public static bool PassesThroughLink(string root, string file)
    {
        try
        {
            EnsureNoLinks(root, file, file);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    /// <summary>
    ///     True when <paramref name="directory" /> is on a case-sensitive file system. Creates a temporary file with a
    ///     lowercase name and checks whether the uppercase spelling resolves to it.
    /// </summary>
    internal static bool ProbeCaseSensitive(string directory)
    {
        var name = ".bevel-case-probe-" + Guid.NewGuid().ToString("N");
        var lower = Path.Combine(directory, name);
        try
        {
            File.WriteAllBytes(lower, []);
            return !File.Exists(Path.Combine(directory, name.ToUpperInvariant()));
        }
        finally
        {
            try
            {
                File.Delete(lower);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
