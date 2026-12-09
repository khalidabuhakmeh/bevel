using System.Globalization;
using System.Text;

namespace Bevel.Git.Internal;

/// <summary>Contributor rules applied while parsing.</summary>
internal sealed record GitContributorOptions(bool IncludeCoAuthors = true, bool ExcludeBots = true, int? MaxContributors = null);

/// <summary>
///     Parses <c>git -c core.quotepath=off log -z --format=… --name-status -M</c> output. Layout (verified against git 2.54):
///     tokens separated by NUL; a commit is <c>\x01SHA</c>, <c>date</c> [, <c>name</c>, <c>email</c>, <c>coAuthors</c>], then one
///     empty token (the commit terminator), then name-status entries: a status token (the first one carries a leading
///     <c>\n</c>, e.g. <c>\nM</c>) followed by one path, or two for <c>R###</c>. Commits arrive newest first.
/// </summary>
internal static class GitLogParser
{
    public const string FormatDates = "%x01%H%x00%cI%x00";
    public const string FormatContributors = "%x01%H%x00%cI%x00%aN%x00%aE%x00%(trailers:key=Co-authored-by,valueonly,unfold,separator=%x1f)%x00";

    /// <summary>The same shape as <see cref="FormatContributors" /> with an empty co-author field (git without trailer separators).</summary>
    public const string FormatContributorsNoTrailers = "%x01%H%x00%cI%x00%aN%x00%aE%x00%x00";

    private sealed class Person
    {
        public string Key = "";
        public string Name = "";
        public string Email = "";
        public int Commits;
        public DateTimeOffset Earliest;
    }

    private sealed class Entry
    {
        public DateTimeOffset Created;
        public DateTimeOffset LastModified;
        public string? Sha;
        public bool GoneAtHead;
        public Dictionary<string, Person> People = new(StringComparer.Ordinal);
    }

    /// <summary>Distinct Co-authored-by identities in a contributors-format log.</summary>
    public static HashSet<(string Name, string Email)> CollectCoAuthors(string z)
    {
        var set = new HashSet<(string, string)>();
        var t = z.Split('\0');
        for (var i = 0; i + 4 < t.Length; i++)
        {
            if (t[i].Length == 0 || t[i][0] != '\x01') continue;
            var co = t[i + 4];
            if (co.Length == 0) continue;
            foreach (var raw in co.Split('\x1f'))
                if (ParseCoAuthor(raw) is { } c) set.Add(c);
        }

        return set;
    }

    public static Dictionary<string, GitFileInfo> Parse(string z, bool withContributors, GitContributorOptions? options = null,
        IReadOnlyDictionary<(string Name, string Email), (string Name, string Email)>? coAuthorMap = null)
    {
        options ??= new GitContributorOptions();
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        var renames = new List<(string Old, string New)>(); // newest first
        try
        {
            ParseInto(z, withContributors, options, entries, renames, coAuthorMap);
        }
        catch (Exception)
        {
            // Malformed tail: keep what was parsed.
        }

        // Carry history across renames, oldest rename first so chains resolve.
        for (var i = renames.Count - 1; i >= 0; i--)
        {
            var (oldPath, newPath) = renames[i];
            if (!entries.TryGetValue(oldPath, out var o) || !entries.TryGetValue(newPath, out var n)) continue;
            if (o.Created < n.Created) n.Created = o.Created;
            foreach (var (key, p) in o.People)
            {
                if (n.People.TryGetValue(key, out var existing))
                {
                    existing.Commits += p.Commits;
                    if (p.Earliest < existing.Earliest) existing.Earliest = p.Earliest;
                }
                else
                {
                    n.People[key] = new Person { Key = p.Key, Name = p.Name, Email = p.Email, Commits = p.Commits, Earliest = p.Earliest };
                }
            }
        }

        var result = new Dictionary<string, GitFileInfo>(StringComparer.Ordinal);
        foreach (var (path, e) in entries)
        {
            if (e.GoneAtHead) continue;
            result[path] = new GitFileInfo(e.Created, e.LastModified, e.Sha, Order(e.People.Values, options));
        }

        return result;
    }

    private static IReadOnlyList<GitContributor> Order(IEnumerable<Person> people, GitContributorOptions o)
    {
        var q = people
            .OrderByDescending(p => p.Commits)
            .ThenBy(p => p.Earliest)
            .ThenBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => new GitContributor(p.Name, p.Email, p.Commits));
        if (o.MaxContributors is { } max) q = q.Take(max);
        return q.ToArray();
    }

    private static void ParseInto(string z, bool withContributors, GitContributorOptions opt,
        Dictionary<string, Entry> entries, List<(string, string)> renames,
        IReadOnlyDictionary<(string Name, string Email), (string Name, string Email)>? coMap)
    {
        var t = z.Split('\0');
        var i = 0;
        while (i < t.Length)
        {
            var tok = t[i];
            if (tok.Length == 0 || tok[0] != '\x01') { i++; continue; }

            var need = withContributors ? 5 : 2;
            if (i + need > t.Length) return;
            var sha = tok[1..];
            var dateOk = DateTimeOffset.TryParse(t[i + 1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date);
            string name = "", email = "", co = "";
            if (withContributors)
            {
                name = t[i + 2];
                email = t[i + 3];
                co = t[i + 4];
            }

            i += need;
            if (i < t.Length && t[i].Length == 0) i++; // commit terminator

            var people = withContributors && dateOk ? CommitPeople(name, email, co, opt, coMap) : null;
            var seenThisCommit = new HashSet<string>(StringComparer.Ordinal);

            // Name-status entries until the next record.
            while (i < t.Length)
            {
                var s = t[i];
                if (s.Length > 0 && s[0] == '\x01') break;
                s = s.TrimStart('\n', '\r');
                if (s.Length == 0) { i++; continue; }
                var kind = s[0];
                if (kind is 'R' or 'C')
                {
                    if (i + 2 >= t.Length) return;
                    var oldPath = Norm(t[i + 1]);
                    var newPath = Norm(t[i + 2]);
                    i += 3;
                    if (!dateOk) continue;
                    if (kind == 'R')
                    {
                        Touch(entries, oldPath, sha, date, people, seenThisCommit, renameOld: true);
                        Touch(entries, newPath, sha, date, people, seenThisCommit);
                        renames.Add((oldPath, newPath));
                    }
                    else
                    {
                        Touch(entries, newPath, sha, date, people, seenThisCommit);
                    }

                    continue;
                }

                if (i + 1 >= t.Length) return;
                var path = Norm(t[i + 1]);
                i += 2;
                if (!dateOk) continue;
                if (kind == 'D') Touch(entries, path, sha, date, null, seenThisCommit, deleted: true);
                else Touch(entries, path, sha, date, people, seenThisCommit);
            }
        }
    }

    private static void Touch(Dictionary<string, Entry> entries, string path, string sha, DateTimeOffset date,
        List<Person>? people, HashSet<string> seen, bool deleted = false, bool renameOld = false)
    {
        if (path.Length == 0) return;
        if (!entries.TryGetValue(path, out var e))
        {
            // First (newest) sighting decides whether the file still exists at HEAD.
            e = new Entry { Created = date, LastModified = date, Sha = sha, GoneAtHead = deleted || renameOld };
            entries[path] = e;
        }
        else if (!deleted)
        {
            e.Created = date;
        }

        if (people is null || renameOld) return;
        foreach (var p in people)
        {
            // A person listed twice on one commit (author and co-author) counts once.
            if (!seen.Add(path + "\0" + p.Key)) continue;
            if (e.People.TryGetValue(p.Key, out var cur))
            {
                cur.Commits++;
                if (date < cur.Earliest) cur.Earliest = date;
            }
            else
            {
                e.People[p.Key] = new Person { Key = p.Key, Name = p.Name, Email = p.Email, Commits = 1, Earliest = date };
            }
        }
    }

    private static List<Person> CommitPeople(string name, string email, string co, GitContributorOptions opt,
        IReadOnlyDictionary<(string Name, string Email), (string Name, string Email)>? coMap)
    {
        var list = new List<Person>();
        Add(list, name.Trim(), email.Trim(), opt);
        if (opt.IncludeCoAuthors && co.Length > 0)
            foreach (var raw in co.Split('\x1f'))
                if (ParseCoAuthor(raw) is { } c)
                {
                    if (coMap is not null && coMap.TryGetValue(c, out var m)) c = m;
                    Add(list, c.Name, c.Email, opt);
                }
        return list;
    }

    private static void Add(List<Person> list, string name, string email, GitContributorOptions opt)
    {
        if (name.Length == 0 && email.Length == 0) return;
        if (opt.ExcludeBots && IsBot(name, email)) return;
        var key = email.Length > 0 ? "e:" + email.ToLowerInvariant() : "n:" + name;
        if (list.Any(p => p.Key == key)) return;
        list.Add(new Person { Key = key, Name = name, Email = email });
    }

    internal static (string Name, string Email)? ParseCoAuthor(string raw)
    {
        var s = raw.Trim();
        var lt = s.LastIndexOf('<');
        if (lt <= 0 || !s.EndsWith('>')) return null;
        var name = s[..lt].Trim();
        var email = s[(lt + 1)..^1].Trim();
        return name.Length == 0 || email.Length == 0 ? null : (name, email);
    }

    internal static bool IsBot(string name, string email)
    {
        return name.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase)
               || email.EndsWith("[bot]@users.noreply.github.com", StringComparison.OrdinalIgnoreCase)
               || email.Equals("noreply@github.com", StringComparison.OrdinalIgnoreCase);
    }

    private static string Norm(string path)
    {
        return path.Replace('\\', '/').Normalize(NormalizationForm.FormC);
    }
}
