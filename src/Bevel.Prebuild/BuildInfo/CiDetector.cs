namespace Bevel.Prebuild.BuildInfo;

/// <summary>Detects the CI system from an allow-list of environment variables and merges it with git data. Pure.</summary>
internal static class CiDetector
{
    /// <summary>The only environment variables the build-info mode ever reads.</summary>
    public static readonly IReadOnlyList<string> AllowedVariables =
    [
        "CI", "GITHUB_ACTIONS", "GITHUB_RUN_NUMBER", "GITHUB_RUN_ID", "GITHUB_SERVER_URL", "GITHUB_REPOSITORY",
        "GITHUB_REF_TYPE", "GITHUB_REF_NAME", "GITHUB_SHA",
        "TF_BUILD", "BUILD_BUILDNUMBER", "BUILD_BUILDID", "SYSTEM_COLLECTIONURI", "SYSTEM_TEAMPROJECT",
        "BUILD_SOURCEBRANCH", "BUILD_SOURCEVERSION",
        "GITLAB_CI", "CI_PIPELINE_IID", "CI_PIPELINE_ID", "CI_PIPELINE_URL", "CI_COMMIT_TAG", "CI_COMMIT_BRANCH",
        "CI_COMMIT_SHA"
    ];

    private const string TagsPrefix = "refs/tags/";
    private const string HeadsPrefix = "refs/heads/";

    /// <summary>Detects the CI system; null when none is recognised.</summary>
    public static CiDetection? Detect(IReadOnlyDictionary<string, string?> env)
    {
        string? Get(string name) => env.TryGetValue(name, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        bool IsTrue(string name) => string.Equals(Get(name), "true", StringComparison.OrdinalIgnoreCase);

        if (IsTrue("GITHUB_ACTIONS"))
        {
            var id = Get("GITHUB_RUN_ID");
            var server = Get("GITHUB_SERVER_URL");
            var repo = Get("GITHUB_REPOSITORY");
            var url = id is not null && server is not null && repo is not null
                ? RepositoryUrlNormalizer.SanitizeHttpUrl($"{server.TrimEnd('/')}/{repo}/actions/runs/{id}")
                : null;
            var refType = Get("GITHUB_REF_TYPE");
            var refName = Get("GITHUB_REF_NAME");
            return new CiDetection(new CiModel("GitHub", Get("GITHUB_RUN_NUMBER"), id, url),
                refType == "tag" ? refName : null, refType == "branch" ? refName : null, Get("GITHUB_SHA"));
        }

        if (IsTrue("TF_BUILD"))
        {
            var id = Get("BUILD_BUILDID");
            var coll = Get("SYSTEM_COLLECTIONURI");
            var project = Get("SYSTEM_TEAMPROJECT");
            string? url = null;
            if (id is not null && coll is not null && project is not null)
                url = RepositoryUrlNormalizer.SanitizeHttpUrl(
                    $"{coll.TrimEnd('/')}/{Uri.EscapeDataString(project)}/_build/results?buildId={Uri.EscapeDataString(id)}");
            var branchRef = Get("BUILD_SOURCEBRANCH");
            string? tag = null, branch = null;
            if (branchRef is not null && branchRef.StartsWith(TagsPrefix, StringComparison.Ordinal))
                tag = branchRef[TagsPrefix.Length..];
            else if (branchRef is not null && branchRef.StartsWith(HeadsPrefix, StringComparison.Ordinal))
                branch = branchRef[HeadsPrefix.Length..];
            return new CiDetection(new CiModel("AzureDevOps", Get("BUILD_BUILDNUMBER"), id, url), tag, branch,
                Get("BUILD_SOURCEVERSION"));
        }

        if (IsTrue("GITLAB_CI"))
            return new CiDetection(
                new CiModel("GitLab", Get("CI_PIPELINE_IID"), Get("CI_PIPELINE_ID"),
                    RepositoryUrlNormalizer.SanitizeHttpUrl(Get("CI_PIPELINE_URL"))),
                Get("CI_COMMIT_TAG"), Get("CI_COMMIT_BRANCH"), Get("CI_COMMIT_SHA"));

        if (IsTrue("CI"))
            return new CiDetection(new CiModel("CI", null, null, null));

        return null;
    }

    /// <summary>
    ///     Merges git data with CI values: a git value always wins; CI fills a missing tag, a missing (detached) branch and
    ///     a missing hash.
    /// </summary>
    public static GitModel Merge(GitModel git, CiDetection? ci)
    {
        if (ci is null) return git;
        var sha = GitOutputParser.IsHash(ci.Sha) ? ci.Sha!.ToLowerInvariant() : null;
        var tag = git.Tag ?? ci.Tag;
        return git with
        {
            Hash = git.Hash ?? sha,
            Tag = tag,
            // A CI-supplied tag points at this commit.
            CommitsSinceTag = git.Tag is null && ci.Tag is not null ? git.CommitsSinceTag ?? 0 : git.CommitsSinceTag,
            Branch = git.Branch ?? ci.Branch
        };
    }
}
