using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Bevel.Pagefind.Internal;

/// <summary>The pinned Pagefind version, its per-platform assets and SHA-256 hashes (findings, Task 1).</summary>
internal static partial class PagefindAssets
{
    public const string PinnedVersion = "1.6.0";

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$")]
    public static partial Regex VersionPattern();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    public static partial Regex Sha256Pattern();

    /// <summary>RID → (target triple, SHA-256 of the pinned archive).</summary>
    public static readonly IReadOnlyDictionary<string, (string Target, string Sha256)> Pinned = new Dictionary<string, (string, string)>
    {
        ["osx-arm64"] = ("aarch64-apple-darwin", "43f17bec7ad55947f06c8f9689a1ac2c5d1ea7c96294bceaa3cc4e7152c1cf55"),
        ["osx-x64"] = ("x86_64-apple-darwin", "2459b1ab8b5d27375a4aedf856f1d6060e5508d18a769238d672c07eaca2fe96"),
        ["linux-x64"] = ("x86_64-unknown-linux-musl", "004d40c9a644c995dadc42b8031196c6f17e7a6dacf9a6c15c63286dd6ead5f2"),
        ["linux-arm64"] = ("aarch64-unknown-linux-musl", "ad286f25e3109a2c6c740bb46998f75e1eae93df41f64c4699f0c2bc8db101ce"),
        ["win-x64"] = ("x86_64-pc-windows-msvc", "11fc76e8efec23bae11b7100fbf596438b59cc6da2097cf63f3a8ced3802f270"),
        ["win-arm64"] = ("aarch64-pc-windows-msvc", "579c02beb9c98edc096b30bb226566847c5779b1c0f4b3071286603552e236a0"),
    };

    /// <summary>Maps an OS (<c>win</c>, <c>osx</c>, <c>linux</c>) and architecture to a supported RID, or <c>null</c>.</summary>
    public static string? TryGetRid(string os, Architecture arch)
    {
        var a = arch switch { Architecture.X64 => "x64", Architecture.Arm64 => "arm64", _ => null };
        if (a is null || os is not ("win" or "osx" or "linux")) return null;
        return $"{os}-{a}";
    }

    public static string AssetName(string version, string rid) => $"pagefind-v{version}-{Pinned[rid].Target}.tar.gz";

    public static string AssetUrl(string version, string rid) =>
        $"https://github.com/Pagefind/pagefind/releases/download/v{version}/{AssetName(version, rid)}";

    public static string BinaryName(string rid) => rid.StartsWith("win-", StringComparison.Ordinal) ? "pagefind.exe" : "pagefind";
}
