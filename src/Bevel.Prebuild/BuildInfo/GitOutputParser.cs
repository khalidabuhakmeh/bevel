using System.Globalization;
using System.Text.RegularExpressions;

namespace Bevel.Prebuild.BuildInfo;

/// <summary>Parses the output of the git commands used by the build-info mode. Pure.</summary>
internal static partial class GitOutputParser
{
    [GeneratedRegex(@"^(?<tag>.+)-(?<n>\d+)-g(?<h>[0-9a-f]{4,64})(?<dirty>-dirty)?$")]
    private static partial Regex LongDescribe();

    [GeneratedRegex(@"^(?<h>[0-9a-f]{4,64})(?<dirty>-dirty)?$")]
    private static partial Regex BareDescribe();

    [GeneratedRegex(@"^[0-9a-fA-F]{7,64}$")]
    private static partial Regex HexHash();

    /// <summary>True when <paramref name="value" /> is a plausible git object id (7-64 hex digits).</summary>
    public static bool IsHash(string? value) => value is not null && HexHash().IsMatch(value);

    /// <summary>Parses <c>git log -1 --format=%H%x00%cI%x00%an%x00%s</c>. Null when the hash is missing or invalid.</summary>
    public static GitModel? ParseLog(string? output)
    {
        if (string.IsNullOrEmpty(output)) return null;
        var parts = output.TrimEnd('\n', '\r').Split('\0');
        if (parts.Length < 1 || !IsHash(parts[0].Trim())) return null;

        DateTimeOffset? date = null;
        if (parts.Length > 1 && DateTimeOffset.TryParse(parts[1].Trim(), CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out var d))
            date = d;

        return new GitModel
        {
            Hash = parts[0].Trim().ToLowerInvariant(),
            CommitDate = date,
            AuthorName = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null,
            Subject = parts.Length > 3 && parts[3].Length > 0 ? parts[3] : null
        };
    }

    /// <summary>
    ///     Parses <c>git describe --tags --long --dirty --always</c>: <c>tag-N-gHASH[-dirty]</c> (the tag may contain
    ///     dashes) or, with no tags, <c>HASH[-dirty]</c>.
    /// </summary>
    public static (string? Tag, int? CommitsSinceTag, bool? IsDirty) ParseDescribe(string? output)
    {
        var s = output?.Trim();
        if (string.IsNullOrEmpty(s)) return (null, null, null);

        var m = LongDescribe().Match(s);
        if (m.Success && int.TryParse(m.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            return (m.Groups["tag"].Value, n, m.Groups["dirty"].Success);

        var b = BareDescribe().Match(s);
        return b.Success ? (null, null, b.Groups["dirty"].Success) : (null, null, null);
    }

    /// <summary>Parses <c>rev-parse --abbrev-ref HEAD</c>; <c>HEAD</c> (detached) and blanks give null.</summary>
    public static string? ParseBranch(string? output)
    {
        var s = output?.Trim();
        return string.IsNullOrEmpty(s) || s == "HEAD" ? null : s;
    }
}
