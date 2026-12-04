using Microsoft.Extensions.DependencyInjection;

namespace Bevel;

/// <summary>
///     <c>bevel.build</c>: facts about the build. Field allowlist (security review R6): hashes, branch, tag, dirty flag,
///     commit date, subject, commit/repository/run URLs (sanitized), CI provider and run number, toolchain and versions.
///     The commit author name is deliberately never shown.
/// </summary>
internal sealed class BuildPanel : IBevelDevToolsPanel
{
    public string Id => "bevel.build";
    public string Title => "Build";
    public int Order => 0;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Both;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        var info = context.Services.GetService<BevelBuildInfo>();
        if (info is not { Enabled: true })
            return ValueTask.FromResult(DevToolsPanelResult.Unavailable(
                "No build info. Set the BevelBuildInfo MSBuild property to true to embed git, toolchain and CI facts."));
        return ValueTask.FromResult(Build(info));
    }

    internal static DevToolsPanelResult Build(BevelBuildInfo info)
    {
        var git = info.Git;
        var parts = new List<string>();
        if (git.ShortHash is { Length: > 0 } hash) parts.Add(hash);
        if (git.Branch is { Length: > 0 } branch) parts.Add(branch);
        if (git.IsDirty == true) parts.Add("dirty");

        var rows = new List<DevToolsKeyValueRow>();

        void Add(string label, string? value, string? href = null)
        {
            if (!string.IsNullOrWhiteSpace(value)) rows.Add(new DevToolsKeyValueRow(label, DevToolsText.Safe(value), href));
        }

        Add("Commit", git.ShortHash);
        Add("Full hash", git.Hash);
        Add("Branch", git.Branch);
        if (git.Tag is not null)
            Add("Tag", git.CommitsSinceTag is > 0 ? $"{git.Tag} (+{git.CommitsSinceTag})" : git.Tag);
        Add("Commit date", git.CommitDate?.ToString("u"));
        Add("Subject", DevToolsText.Safe(git.Subject, 200));
        if (DevToolsUrl.Sanitize(git.CommitUrl) is { } commitUrl) Add("Commit URL", commitUrl, commitUrl);
        if (DevToolsUrl.Sanitize(info.RepositoryUrl) is { } repo) Add("Repository", repo, repo);
        Add("Version", info.Version);
        Add("Informational version", info.InformationalVersion);
        Add("Bevel", info.Toolchain.BevelVersion);
        Add("SDK", info.Toolchain.SdkVersion);
        Add("Target framework", info.Toolchain.TargetFramework);
        Add("Runtime", info.Toolchain.RuntimeVersion);
        if (info.Ci is { } ci)
        {
            Add("CI", ci.Provider);
            Add("CI run number", ci.RunNumber);
            if (DevToolsUrl.Sanitize(ci.RunUrl) is { } runUrl) Add("CI run URL", runUrl, runUrl);
        }

        var blocks = new List<DevToolsBlock>();
        if (git.IsDirty is { } dirty)
            blocks.Add(new DevToolsBadgeListBlock(
                [new DevToolsBadge(dirty ? "dirty" : "clean", dirty ? DevToolsTone.Warning : DevToolsTone.Success)]));
        blocks.Add(new DevToolsKeyValueBlock(rows));

        return new DevToolsPanelResult
        {
            Status = git.IsDirty == true ? DevToolsPanelStatus.Info : DevToolsPanelStatus.Ok,
            Summary = parts.Count == 0 ? "build info" : string.Join(" · ", parts),
            Blocks = blocks
        };
    }
}
