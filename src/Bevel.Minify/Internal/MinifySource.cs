using Microsoft.Extensions.Hosting;

namespace Bevel.Minify.Internal;

/// <summary>A validated source file under the content root.</summary>
internal sealed record MinifySource(string FullPath, string Relative)
{
    public static MinifySource Resolve(IHostEnvironment environment, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("A source path is required.", nameof(path));
        var root = Path.GetFullPath(environment.ContentRootPath);
        var full = Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(root, path));
        Validate(root, full, path);
        var rel = Path.GetRelativePath(root, full).Replace('\\', '/');
        return new MinifySource(full, rel);
    }

    /// <summary>Re-checks containment, existence and symlinks; call before reading the source.</summary>
    public void Revalidate()
    {
        var root = FullPath;
        for (var i = Relative.Split('/').Length; i > 0; i--) root = Path.GetDirectoryName(root) ?? root;
        Validate(root, FullPath, FullPath);
    }

    private static void Validate(string root, string full, string original)
    {
        if (!BevelOutputSafety.IsSameOrUnder(root, full))
            throw new InvalidOperationException(
                $"Minify source '{original}' resolves to '{full}', which is outside the content root '{root}'.");
        if (!File.Exists(full))
            throw new FileNotFoundException($"Minify source '{full}' does not exist or is not a regular file.", full);
        var info = new FileInfo(full);
        if (info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
            BevelOutputSafety.PassesThroughLink(root, full))
            throw new InvalidOperationException($"Minify source '{full}' is or passes through a symbolic link, which is not allowed.");
    }
}
