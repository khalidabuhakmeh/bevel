using Microsoft.Extensions.FileSystemGlobbing;

namespace Bevel.Minify.Internal;

/// <summary>Case-insensitive glob matcher for <see cref="BevelMinifyOptions.Exclude" />.</summary>
internal sealed class ExcludeMatcher
{
    private readonly Matcher _matcher = new(StringComparison.OrdinalIgnoreCase);
    private readonly bool _any;

    public ExcludeMatcher(IEnumerable<string> patterns)
    {
        foreach (var raw in patterns)
        {
            var p = raw.Trim().Replace('\\', '/');
            if (p.Length == 0) continue;
            _matcher.AddInclude(p.Contains('/') ? p : "**/" + p);
            _any = true;
        }
    }

    /// <summary>True when <paramref name="relativePath" /> matches an exclude glob.</summary>
    public bool IsExcluded(string relativePath)
    {
        if (!_any) return false;
        var rel = relativePath.Replace('\\', '/').TrimStart('/');
        return _matcher.Match(rel).HasMatches;
    }
}
