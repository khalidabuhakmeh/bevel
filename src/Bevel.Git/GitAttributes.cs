namespace Bevel.Git;

/// <summary>
///     Base of the git member markers. <see cref="GitMetadata{TItem}" /> only fills members that carry a marker; there is
///     no convention-name fallback.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter | AttributeTargets.Field, AllowMultiple = false,
    Inherited = true)]
public abstract class GitMemberAttribute : Attribute
{
    /// <summary>
    ///     When <c>true</c>, git's value replaces whatever the file supplied (for example front matter). Default
    ///     <c>false</c>: an existing value wins. Git never nulls out a value: with no git data the existing value stays.
    /// </summary>
    public bool Overwrite { get; init; }
}

/// <summary>Marks the member that receives the date of the file's oldest commit (<c>DateTimeOffset?</c>, <c>DateTimeOffset</c> or <c>DateTime?</c>).</summary>
public sealed class GitCreatedAttribute : GitMemberAttribute;

/// <summary>Marks the member that receives the date of the file's newest commit (<c>DateTimeOffset?</c>, <c>DateTimeOffset</c> or <c>DateTime?</c>).</summary>
public sealed class GitLastModifiedAttribute : GitMemberAttribute;

/// <summary>Marks the member that receives the SHA of the file's newest commit (<c>string?</c>).</summary>
public sealed class GitCommitAttribute : GitMemberAttribute;

/// <summary>
///     Marks the member that receives the file's contributors:
///     <c>IReadOnlyList&lt;GitContributor&gt;</c>, <c>GitContributor[]</c>, <c>IReadOnlyList&lt;string&gt;</c> or <c>string[]</c>
///     (names only). Marking a member makes the build collect contributor data.
/// </summary>
public sealed class GitContributorsAttribute : GitMemberAttribute;
