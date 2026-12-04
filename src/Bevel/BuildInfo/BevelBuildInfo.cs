using System.Runtime.InteropServices;

namespace Bevel;

/// <summary>
///     Facts about the build that produced this site: version, git state, toolchain and CI run. The values are
///     compiled into the assembly at build time (nothing is read at runtime except <see cref="BevelToolchainInfo.RuntimeVersion" />),
///     and are exposed as <c>Data.Build</c> and through dependency injection.
/// </summary>
public sealed record BevelBuildInfo
{
    /// <summary>
    ///     A build-info instance with <see cref="Enabled" /> false, empty git data and no CI data.
    /// </summary>
    public static BevelBuildInfo Empty { get; } = new();

    /// <summary>
    ///     False only when collection failed and a fallback was compiled in (the tool crashed or wrote no file); the
    ///     other members are then empty. With <c>BevelBuildInfo=false</c> there is no <c>Build</c> member at all.
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>The project's <c>Version</c> MSBuild property; null when unknown.</summary>
    public string? Version { get; init; }

    /// <summary>The project's informational version (often <c>version+commit</c>); null when unknown.</summary>
    public string? InformationalVersion { get; init; }

    /// <summary>Git state of the working copy at build time. Never null; its members are null outside a git repository.</summary>
    public BevelGitInfo Git { get; init; } = BevelGitInfo.Empty;

    /// <summary>The Bevel, SDK and runtime versions used for the build. Never null.</summary>
    public BevelToolchainInfo Toolchain { get; init; } = new();

    /// <summary>The CI run that produced the build; null when not built on a recognised CI system.</summary>
    public BevelCiInfo? Ci { get; init; }

    /// <summary>
    ///     The normalised <c>https://host/owner/repo</c> repository URL with credentials removed; null when unknown.
    /// </summary>
    public string? RepositoryUrl { get; init; }

    /// <summary>
    ///     Item count per dataset, keyed by dataset name. Supplied by generated code (lazily, from the loaded datasets);
    ///     empty by default.
    /// </summary>
    public IReadOnlyDictionary<string, int> ContentCounts { get; init; } = EmptyCounts;

    private static readonly IReadOnlyDictionary<string, int> EmptyCounts = new Dictionary<string, int>();
}

/// <summary>Git facts captured at build time. All members are null when git was unavailable.</summary>
public sealed record BevelGitInfo
{
    /// <summary>A git info instance with every member null.</summary>
    public static BevelGitInfo Empty { get; } = new();

    /// <summary>The full commit hash; null when unknown.</summary>
    public string? Hash { get; init; }

    /// <summary>The first 7 characters of <see cref="Hash" />; null when the hash is unknown.</summary>
    public string? ShortHash => Hash is null ? null : Hash.Length <= 7 ? Hash : Hash[..7];

    /// <summary>The nearest tag reachable from the commit; null when there is none.</summary>
    public string? Tag { get; init; }

    /// <summary>Commits since <see cref="Tag" />; 0 when the commit is tagged; null when there is no tag.</summary>
    public int? CommitsSinceTag { get; init; }

    /// <summary>The branch name; null for a detached HEAD or when unknown.</summary>
    public string? Branch { get; init; }

    /// <summary>Whether tracked files had uncommitted changes at build time; null when unknown.</summary>
    public bool? IsDirty { get; init; }

    /// <summary>The timestamp of the last commit; null outside git.</summary>
    public DateTimeOffset? CommitDate { get; init; }

    /// <summary>The author name of the last commit; null when unknown.</summary>
    public string? AuthorName { get; init; }

    /// <summary>The subject (first line) of the last commit message, truncated to 200 characters; null when unknown.</summary>
    public string? Subject { get; init; }

    /// <summary>
    ///     A link to the commit on its host (GitHub, GitLab or Azure DevOps); null for other hosts or when the repository
    ///     URL or hash is unknown.
    /// </summary>
    public string? CommitUrl { get; init; }
}

/// <summary>Versions of the tools that produced the build.</summary>
public sealed record BevelToolchainInfo
{
    /// <summary>The Bevel package version used for the build; null when unknown.</summary>
    public string? BevelVersion { get; init; }

    /// <summary>The .NET SDK version used for the build; null when unknown.</summary>
    public string? SdkVersion { get; init; }

    /// <summary>The project's target framework moniker (for example <c>net10.0</c>); null when unknown.</summary>
    public string? TargetFramework { get; init; }

    /// <summary>The runtime the site is running on now (computed at runtime, not compiled in).</summary>
    public string RuntimeVersion => RuntimeInformation.FrameworkDescription;
}

/// <summary>The CI run that produced the build.</summary>
public sealed record BevelCiInfo
{
    /// <summary>The CI system: <c>GitHub</c>, <c>AzureDevOps</c>, <c>GitLab</c> or <c>CI</c> for an unrecognised one.</summary>
    public string? Provider { get; init; }

    /// <summary>The run number shown to users; null when unknown.</summary>
    public string? RunNumber { get; init; }

    /// <summary>The unique run id; null when unknown.</summary>
    public string? RunId { get; init; }

    /// <summary>A link to the run; null when unknown.</summary>
    public string? RunUrl { get; init; }
}
