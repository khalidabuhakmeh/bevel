namespace Bevel.Git;

/// <summary>Git history of one file.</summary>
/// <param name="Created">Date of the oldest commit that touched the file (committer date).</param>
/// <param name="LastModified">Date of the newest commit that touched the file (committer date).</param>
/// <param name="LastCommitSha">SHA of the newest commit, or <c>null</c> when the value is not from a commit (file-time fallback).</param>
/// <param name="Contributors">Contributors, most commits first. Empty when not requested or unknown; never <c>null</c>.</param>
public sealed record GitFileInfo(
    DateTimeOffset Created,
    DateTimeOffset LastModified,
    string? LastCommitSha,
    IReadOnlyList<GitContributor> Contributors);
