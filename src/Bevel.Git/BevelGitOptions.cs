namespace Bevel.Git;

/// <summary>Which part of the repository one <c>git log</c> run covers.</summary>
public enum GitPathScope
{
    /// <summary>Only the folders of the datasets that ask for git data (default). One run per folder.</summary>
    DatasetFolders,

    /// <summary>The whole repository in a single run.</summary>
    Repository
}

/// <summary>What to do for a file that git has no history for.</summary>
public enum GitFallback
{
    /// <summary>Return nothing (default).</summary>
    None,

    /// <summary>Use the file's last write time for both dates (no SHA, no contributors).</summary>
    FileTime
}

/// <summary>Options for <see cref="BevelGitServiceCollectionExtensions.AddBevelGit" />.</summary>
public sealed class BevelGitOptions
{
    private int? _maxContributors;

    /// <summary>When <c>false</c>, git is never run and every lookup returns nothing. Default <c>true</c>.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Longest a single git run may take before it is killed. Default 30 seconds.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Which part of the repository is logged. Default <see cref="GitPathScope.DatasetFolders" />.</summary>
    public GitPathScope PathScope { get; set; } = GitPathScope.DatasetFolders;

    /// <summary>Extra folders (<c>@/</c> repo paths or absolute) loaded together with the first scoped run.</summary>
    public IList<string> Paths { get; } = new List<string>();

    /// <summary>
    ///     Most distinct folders that get their own <c>git log</c> run. The next folder switches to one repository-wide run.
    ///     Default 16.
    /// </summary>
    public int MaxScopeRuns { get; set; } = 16;

    /// <summary>Report BEVEL138 when the repository is a shallow clone (dates and contributors may be wrong). Default <c>true</c>.</summary>
    public bool WarnOnShallowClone { get; set; } = true;

    /// <summary>What to return for files without git history. Default <see cref="GitFallback.None" />.</summary>
    public GitFallback Fallback { get; set; } = GitFallback.None;

    /// <summary>Most git output read from one run. More is treated as a failure (BEVEL139). Default 128 MB.</summary>
    public long MaxOutputBytes { get; set; } = 128L * 1024 * 1024;

    /// <summary>Leave bot accounts (<c>[bot]</c> names, GitHub noreply and web-flow identities) out of contributors. Default <c>true</c>.</summary>
    public bool ExcludeBots { get; set; } = true;

    /// <summary>Count <c>Co-authored-by:</c> trailers as contributors. Default <c>true</c>.</summary>
    public bool IncludeCoAuthors { get; set; } = true;

    /// <summary>Most contributors kept per file (after ordering), or <c>null</c> for all. Must be positive.</summary>
    public int? MaxContributors
    {
        get => _maxContributors;
        set
        {
            if (value is <= 0) throw new ArgumentOutOfRangeException(nameof(value), value, "MaxContributors must be positive or null.");
            _maxContributors = value;
        }
    }

    /// <summary>The git executable to run. Default <c>git</c> (found on <c>PATH</c>).</summary>
    public string GitExecutable { get; set; } = "git";
}
