using System.Runtime.CompilerServices;
using Bevel.Git.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Git;

/// <summary>
///     Ready-made type-level processor that fills git data onto members you mark with <see cref="GitCreatedAttribute" />,
///     <see cref="GitLastModifiedAttribute" />, <see cref="GitCommitAttribute" /> and
///     <see cref="GitContributorsAttribute" />. Put <c>[Process&lt;GitMetadata&lt;Post&gt;&gt;]</c> on the item type
///     (it needs a <c>string SourcePath</c> member). Nothing reaches an unmarked member. By default an existing value
///     (for example from front matter) wins; set <see cref="GitMemberAttribute.Overwrite" /> to let git win.
///     Requires <c>services.AddBevelGit()</c> in your <c>IBevelDataStartup</c>.
/// </summary>
/// <remarks>
///     Build errors use the package codes BEVEL140 (no marked members or invalid marked member), BEVEL141 (no
///     <c>SourcePath</c> member) and BEVEL142 (<c>AddBevelGit()</c> not called).
/// </remarks>
/// <typeparam name="TItem">The dataset's item type (a class, record or struct).</typeparam>
public sealed class GitMetadata<TItem> : IProcessor<TItem>
{
    private static readonly ConditionalWeakTable<BevelLoadContext, HashSet<Type>> Reported = new();

    private readonly IGitHistory? _git;
    private readonly GitMemberMap _map;
    private bool _missingReported;
    private readonly BevelLoadContext _ctx;

    /// <summary>Creates the processor with an explicit history service.</summary>
    public GitMetadata(IGitHistory git, BevelLoadContext ctx) : this(ctx, git)
    {
        ArgumentNullException.ThrowIfNull(git);
    }

    /// <summary>Creates the processor from DI; a missing <c>AddBevelGit()</c> becomes an actionable build error.</summary>
    [ActivatorUtilitiesConstructor]
    public GitMetadata(IServiceProvider services, BevelLoadContext ctx) : this(ctx, services.GetService<IGitHistory>())
    {
    }

    private GitMetadata(BevelLoadContext ctx, IGitHistory? git)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        _ctx = ctx;
        _git = git;
        _map = GitMemberMap.For(typeof(TItem));
        var set = Reported.GetOrCreateValue(ctx);
        bool first;
        lock (set) first = set.Add(typeof(TItem));
        if (first)
            foreach (var error in _map.Errors)
                ctx.ReportError(error.Contains("SourcePath", StringComparison.Ordinal) && error.Contains("no readable", StringComparison.Ordinal) ? "BEVEL141" : "BEVEL140", error);
        if (_map.HasContributors) _git?.Request(GitFields.Contributors);
    }

    /// <inheritdoc />
    public ProcessResult<TItem> Process(TItem item)
    {
        if (item is null || _map.Errors.Count > 0) return item!;
        if (_git is null)
        {
            if (!_missingReported)
            {
                _missingReported = true;
                _ctx.ReportError("BEVEL142",
                    $"GitMetadata<{typeof(TItem).Name}> needs the git history service, which is not registered. Call services.AddBevelGit() in your IBevelDataStartup.ConfigureServices.");
            }

            return item;
        }

        var sourcePath = _map.SourcePath!.GetValue(item) as string;
        if (string.IsNullOrWhiteSpace(sourcePath)) return item;
        var info = _git.Find(sourcePath, _map.Fields);
        if (info is null) return item;

        object boxed = item;
        object? target = null; // lazily created copy (record clone / boxed struct) so unchanged items keep their instance
        foreach (var m in _map.Members)
        {
            var current = m.Property.GetValue(target ?? boxed);
            if (!TryCompute(m, current, info, out var value)) continue;
            if (target is null)
            {
                if (typeof(TItem).IsValueType) target = boxed;
                else if (_map.Clone is not null) target = _map.Clone.Invoke(boxed, null)!;
                else target = boxed;
            }

            m.Property.SetValue(target, value);
        }

        return target is null ? item : (TItem)target;
    }

    private static bool TryCompute(GitMember m, object? current, GitFileInfo info, out object? value)
    {
        value = null;
        switch (m.Shape)
        {
            case GitMemberShape.DateTimeOffsetNullable:
            case GitMemberShape.DateTimeOffsetValue:
            case GitMemberShape.DateTimeNullable:
            {
                var git = m.Kind == GitMemberKind.Created ? info.Created : info.LastModified;
                var wanted = m.Shape == GitMemberShape.DateTimeNullable ? (object)git.UtcDateTime : git;
                var isSet = current is not null && !current.Equals(m.Shape == GitMemberShape.DateTimeOffsetValue ? default(DateTimeOffset) : null);
                if (isSet && !m.Overwrite) return false;
                if (Equals(current, wanted)) return false;
                value = wanted;
                return true;
            }
            case GitMemberShape.String:
            {
                if (string.IsNullOrEmpty(info.LastCommitSha)) return false;
                var isSet = current is string { Length: > 0 };
                if (isSet && !m.Overwrite) return false;
                if (Equals(current, info.LastCommitSha)) return false;
                value = info.LastCommitSha;
                return true;
            }
            default:
            {
                var currentCount = current switch
                {
                    IReadOnlyCollection<GitContributor> a => a.Count,
                    IReadOnlyCollection<string> b => b.Count,
                    System.Collections.ICollection c => c.Count,
                    _ => 0
                };
                var git = info.Contributors;
                if (git.Count == 0)
                {
                    if (current is not null) return false;
                    value = Convert(m.Shape, git);
                    return true;
                }

                if (currentCount > 0 && !m.Overwrite) return false;
                var next = Convert(m.Shape, git);
                if (current is not null && SameSequence(current, next)) return false;
                value = next;
                return true;
            }
        }
    }

    private static object Convert(GitMemberShape shape, IReadOnlyList<GitContributor> git)
    {
        return shape switch
        {
            GitMemberShape.ContributorList => git,
            GitMemberShape.ContributorArray => git.ToArray(),
            GitMemberShape.NameList => git.Select(static g => g.Name).ToList().AsReadOnly(),
            _ => git.Select(static g => g.Name).ToArray()
        };
    }

    private static bool SameSequence(object a, object b)
    {
        var x = ((System.Collections.IEnumerable)a).Cast<object>().ToList();
        var y = ((System.Collections.IEnumerable)b).Cast<object>().ToList();
        return x.Count == y.Count && x.Zip(y).All(static p => Equals(p.First, p.Second));
    }
}
