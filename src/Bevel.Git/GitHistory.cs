using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Bevel.Git.Internal;
using Microsoft.Extensions.Options;

namespace Bevel.Git;

/// <summary>
///     The <see cref="IGitHistory" /> implementation: runs <c>git log</c> lazily, once per dataset folder (or once for the
///     whole repository), and caches the result for the rest of the build. Thread-safe; never throws.
/// </summary>
public sealed partial class GitHistory : IGitHistory, IDisposable
{
    private sealed record Repo(string Top);

    private sealed class Loaded
    {
        public GitFields Fields;
        public bool Failed;
    }

    private readonly BevelLoadContext _ctx;
    private readonly BevelGitOptions _o;
    private readonly object _gate = new();
    private readonly Dictionary<string, Loaded> _loaded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GitFileInfo> _map = new(StringComparer.Ordinal);
    private readonly List<string[]> _logArgs = [];
    private int _requested;
    private bool _init;
    private Repo? _repo;
    private int _scopedRuns;
    private bool _warned139;
    private bool _firstScopedRunDone;
    private bool? _trailersSupported;

    /// <summary>Creates the service. Normally resolved from DI after <c>AddBevelGit()</c>.</summary>
    public GitHistory(BevelLoadContext ctx, IOptions<BevelGitOptions> options)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ArgumentNullException.ThrowIfNull(options);
        _ctx = ctx;
        _o = options.Value;
    }

    /// <summary>Number of <c>git log</c> runs so far (tests).</summary>
    internal int LogRunCount
    {
        get { lock (_gate) return _logArgs.Count; }
    }

    /// <summary>Arguments of every <c>git log</c> run so far (tests).</summary>
    internal IReadOnlyList<string[]> LogRuns
    {
        get { lock (_gate) return _logArgs.ToArray(); }
    }

    /// <inheritdoc />
    public bool IsAvailable
    {
        get
        {
            try
            {
                lock (_gate) return EnsureRepo() is not null;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public void Request(GitFields fields)
    {
        Interlocked.Or(ref _requested, (int)fields);
    }

    /// <inheritdoc />
    public GitFileInfo? Find(string path, GitFields fields = GitFields.Dates)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var full = _ctx.ResolveSourcePath(path);
            lock (_gate)
            {
                if ((fields & GitFields.Contributors) != 0) Request(GitFields.Contributors);
                if (EnsureRepo() is { } repo && RelativeTo(repo.Top, full) is { } rel)
                {
                    EnsureLoaded(repo, rel);
                    if (_map.TryGetValue(rel, out var info)) return info;
                }

                if (_o.Enabled && _o.Fallback == GitFallback.FileTime && File.Exists(full))
                {
                    var t = new DateTimeOffset(File.GetLastWriteTimeUtc(full), TimeSpan.Zero);
                    return new GitFileInfo(t, t, null, []);
                }

                return null;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _map.Clear();
            _loaded.Clear();
        }
    }

    private Repo? EnsureRepo()
    {
        if (_init) return _repo;
        _init = true;
        if (!_o.Enabled) return null;
        var work = Directory.Exists(_ctx.RepoRootPath) ? _ctx.RepoRootPath : _ctx.ContentRootPath;
        var r = GitProcess.Run(["rev-parse", "--show-cdup", "--git-dir", "--git-common-dir", "--is-shallow-repository"], work,
            _o.Timeout, 1024 * 1024, _o.GitExecutable);
        if (r.NotFound)
        {
            _ctx.Log("Bevel.Git: not a git repository or git not installed; dates skipped.");
            return null;
        }

        if (!r.Ok)
        {
            if (r.TimedOut || r.Truncated) ReportFailure(r, "rev-parse");
            else _ctx.Log("Bevel.Git: not a git repository or git not installed; dates skipped.");
            return null;
        }

        var lines = r.Text.Replace("\r", "").Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0 && lines.Count > 3) lines.RemoveAt(lines.Count - 1);
        if (lines.Count == 3) lines.Insert(0, "");
        if (lines.Count < 4)
        {
            _ctx.Log("Bevel.Git: unexpected 'git rev-parse' output; dates skipped.");
            return null;
        }

        var top = Path.GetFullPath(Path.Combine(work, lines[0].Trim())).TrimEnd('/', '\\');
        if (top.Length == 0) top = Path.GetFullPath(work);
        var gitDir = Path.GetFullPath(Path.Combine(work, lines[1].Trim()));
        var common = Path.GetFullPath(Path.Combine(work, lines[2].Trim()));
        var shallow = lines[3].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);

        _ctx.RegisterInputFile(Path.Combine(gitDir, "HEAD"));
        _ctx.RegisterInputFile(Path.Combine(gitDir, "logs", "HEAD"));
        _ctx.RegisterInputFile(Path.Combine(common, "packed-refs"));

        if (shallow && _o.WarnOnShallowClone)
            _ctx.ReportWarning("BEVEL138",
                "Bevel.Git: this repository is a shallow clone; Created dates and contributors may be wrong or incomplete. " +
                "Fetch the full history (for example actions/checkout with fetch-depth: 0) or set WarnOnShallowClone = false.");

        _repo = new Repo(top);
        return _repo;
    }

    private static string? RelativeTo(string top, string full)
    {
        var rel = Path.GetRelativePath(top, full);
        if (rel == "." || Path.IsPathRooted(rel) || rel == ".." || rel.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || rel.StartsWith("../", StringComparison.Ordinal))
            return null;
        return rel.Replace('\\', '/').Normalize(NormalizationForm.FormC);
    }

    private static bool Covers(string spec, string rel)
    {
        return spec.Length == 0 || rel == spec || rel.StartsWith(spec + "/", StringComparison.Ordinal);
    }

    private bool WantsContributors => (Volatile.Read(ref _requested) & (int)GitFields.Contributors) != 0;

    private void EnsureLoaded(Repo repo, string rel)
    {
        var wantContrib = WantsContributors;
        string? coverKey = null;
        if (_loaded.ContainsKey("")) coverKey = "";
        else
            foreach (var k in _loaded.Keys)
                if (Covers(k, rel)) { coverKey = k; break; }

        if (coverKey is not null)
        {
            var l = _loaded[coverKey];
            if (!l.Failed && wantContrib && (l.Fields & GitFields.Contributors) == 0) RunLog(repo, [coverKey], rerun: true);
            return;
        }

        if (_o.PathScope == GitPathScope.Repository)
        {
            RunLog(repo, [""], rerun: false);
            return;
        }

        if (_scopedRuns >= Math.Max(1, _o.MaxScopeRuns))
        {
            RunLog(repo, [""], rerun: false);
            return;
        }

        var specs = new List<string> { ChooseSpec(repo, rel) };
        if (!_firstScopedRunDone)
            foreach (var p in _o.Paths)
            {
                if (string.IsNullOrWhiteSpace(p)) continue;
                try
                {
                    if (RelativeTo(repo.Top, _ctx.ResolvePath(p)) is { } pr && !specs.Contains(pr)) specs.Add(pr);
                }
                catch (Exception)
                {
                    // Bad configured path: ignore.
                }
            }

        RunLog(repo, specs, rerun: false);
    }

    private string ChooseSpec(Repo repo, string rel)
    {
        if (_ctx.CurrentDataset?.SourceBase is { Length: > 0 } b && RelativeTo(repo.Top, b) is { } baseRel
            && (baseRel.Length == 0 || Covers(baseRel, rel)))
            return baseRel;
        if (_ctx.CurrentDataset?.SourceBase is { Length: > 0 } b2 && Path.GetFullPath(b2).TrimEnd('/', '\\') == repo.Top && Covers("", rel))
            return "";
        var slash = rel.LastIndexOf('/');
        return slash < 0 ? rel : rel[..slash];
    }

    private void RunLog(Repo repo, List<string> specs, bool rerun)
    {
        var contrib = WantsContributors;
        var wholeRepo = specs.Contains("");
        var args = new List<string> { "-c", "core.quotepath=off", "log", "-z" };
        var format = GitLogParser.FormatDates;
        if (contrib) format = TrailersSupported() ? GitLogParser.FormatContributors : GitLogParser.FormatContributorsNoTrailers;
        args.Add("--format=" + format);
        args.Add("--name-status");
        args.Add("-M");
        args.Add("--");
        if (!wholeRepo)
            foreach (var s in specs) args.Add(":(literal)" + s);

        _logArgs.Add(args.ToArray());
        if (!wholeRepo && !rerun) _scopedRuns++; // a contributors refresh of a loaded folder is not a new folder
        if (!rerun && !wholeRepo) _firstScopedRunDone = true;

        var r = GitProcess.Run(args, repo.Top, _o.Timeout, _o.MaxOutputBytes, _o.GitExecutable);
        var emptyRepo = !r.Ok && !r.TimedOut && !r.NotFound && !r.Truncated &&
                        r.Stderr.Contains("does not have any commits yet", StringComparison.OrdinalIgnoreCase);
        var ok = r.Ok || emptyRepo;
        if (!ok) ReportFailure(r, "log");

        if (wholeRepo && !rerun)
        {
            _loaded.Clear();
        }

        var fields = GitFields.Dates | (contrib ? GitFields.Contributors : 0);
        if (ok && r.Ok)
        {
            var include = _o.IncludeCoAuthors;
            Dictionary<(string Name, string Email), (string Name, string Email)>? coMap = null;
            if (contrib && include)
            {
                coMap = MapCoAuthors(repo, r.Text);
                if (coMap is null) include = false; // mapping failed: omit co-authors for this run
            }

            var parsed = GitLogParser.Parse(r.Text, contrib,
                new GitContributorOptions(include, _o.ExcludeBots, _o.MaxContributors), coMap);
            foreach (var (k, v) in parsed) _map[k] = v;
        }

        foreach (var s in specs)
        {
            if (_loaded.TryGetValue(s, out var l))
            {
                if (ok) l.Fields = fields;
                else l.Failed = true;
            }
            else
            {
                _loaded[s] = new Loaded { Fields = ok ? fields : GitFields.Dates, Failed = !ok };
            }
        }
    }

    /// <summary>Maps Co-authored-by identities through .mailmap in one <c>git check-mailmap --stdin</c> call. Null (after reporting BEVEL139) on any failure or misaligned output; an empty map when there are no co-authors.</summary>
    private Dictionary<(string Name, string Email), (string Name, string Email)>? MapCoAuthors(Repo repo, string log)
    {
        var ids = GitLogParser.CollectCoAuthors(log);
        var map = new Dictionary<(string, string), (string, string)>();
        if (ids.Count == 0) return map;
        var list = ids.ToList();
        var input = string.Concat(list.Select(static i => i.Name + " <" + i.Email + ">\n"));
        var r = GitProcess.Run(["check-mailmap", "--stdin"], repo.Top, _o.Timeout, _o.MaxOutputBytes, _o.GitExecutable, input);
        if (!r.Ok)
        {
            ReportCoAuthorFailure(r);
            return null;
        }

        var lines = r.Text.Replace("\r", "").Split('\n').ToList();
        while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        if (lines.Count != list.Count)
        {
            ReportCoAuthorFailure(r, "returned output that does not match its input");
            return null;
        }

        for (var i = 0; i < list.Count; i++)
        {
            if (GitLogParser.ParseCoAuthor(lines[i]) is not { } m)
            {
                ReportCoAuthorFailure(r, "returned an unparseable line");
                return null;
            }

            map[list[i]] = m;
        }

        return map;
    }

    private bool TrailersSupported()
    {
        if (_trailersSupported is { } known) return known;
        var r = GitProcess.Run(["--version"], null, _o.Timeout, 64 * 1024, _o.GitExecutable);
        var ok = true;
        if (r.Ok && VersionRegex().Match(r.Text) is { Success: true } m)
        {
            var major = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var minor = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            ok = major > 2 || (major == 2 && minor >= 23);
        }

        _trailersSupported = ok;
        return ok;
    }

    [GeneratedRegex(@"(\d+)\.(\d+)")]
    private static partial Regex VersionRegex();

    private void ReportFailure(GitRunResult r, string what)
    {
        if (_warned139) return;
        _warned139 = true;
        var why = r.TimedOut ? $"timed out after {_o.Timeout.TotalSeconds:0.#}s"
            : r.Truncated ? $"produced more than {_o.MaxOutputBytes} bytes of output"
            : $"failed (exit {r.ExitCode})";
        _ctx.ReportWarning("BEVEL139", $"Bevel.Git: 'git {what}' {why}; git dates and contributors are skipped for the affected files.");
    }

    private void ReportCoAuthorFailure(GitRunResult r, string? reason = null)
    {
        if (_warned139) return;
        _warned139 = true;
        var why = reason ?? (r.TimedOut ? $"timed out after {_o.Timeout.TotalSeconds:0.#}s"
            : r.Truncated ? $"produced more than {_o.MaxOutputBytes} bytes of output"
            : $"failed (exit {r.ExitCode})");
        _ctx.ReportWarning("BEVEL139", $"Bevel.Git: 'git check-mailmap' {why}; co-authors were omitted because mapping them through .mailmap failed.");
    }
}
