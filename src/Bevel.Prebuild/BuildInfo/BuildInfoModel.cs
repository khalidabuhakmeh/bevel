namespace Bevel.Prebuild.BuildInfo;

/// <summary>Git facts gathered by the build-info mode.</summary>
internal sealed record GitModel(
    string? Hash = null,
    string? Tag = null,
    int? CommitsSinceTag = null,
    string? Branch = null,
    bool? IsDirty = null,
    DateTimeOffset? CommitDate = null,
    string? AuthorName = null,
    string? Subject = null)
{
    public static GitModel Empty { get; } = new();
}

/// <summary>CI facts surfaced on the runtime model.</summary>
internal sealed record CiModel(string? Provider, string? RunNumber, string? RunId, string? RunUrl);

/// <summary>What <see cref="CiDetector" /> read from the environment, including git-ish values used as fallbacks.</summary>
internal sealed record CiDetection(
    CiModel Ci,
    string? Tag = null,
    string? Branch = null,
    string? Sha = null);

/// <summary>Everything the emitter needs. <see cref="Enabled" /> false emits toolchain-only data.</summary>
internal sealed record BuildInfoModel(
    bool Enabled,
    string? Version = null,
    string? InformationalVersion = null,
    GitModel? Git = null,
    CiModel? Ci = null,
    string? RepositoryUrl = null,
    string? BevelVersion = null,
    string? SdkVersion = null,
    string? TargetFramework = null);
