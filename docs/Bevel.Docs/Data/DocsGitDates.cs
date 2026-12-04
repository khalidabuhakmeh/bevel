using System.Diagnostics;

namespace Bevel.Docs.Data;

/// <summary>
///     First and last commit date of every docs source file, from one <c>git log</c> over the content folders. Used for the
///     <c>datePublished</c> / <c>dateModified</c> of each page's JSON-LD. Never throws: no git, not a repository, a timeout or
///     a failing exit gives an empty map (pages then fall back to file times, see <see cref="DocsBuild" />).
/// </summary>
public static class DocsGitDates
{
    public const string DiagnosticsYmlPath = "docs/Bevel.Docs/Data/Diagnostics/diagnostics.yml";
    private static readonly string[] Paths = ["docs/Bevel.Docs/Data/Docs", "docs/Bevel.Docs/Data/Diagnostics"];
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>Most git stdout read (a log of the docs folders is far smaller); more means something is wrong.</summary>
    public const int MaxStdoutBytes = 8 * 1024 * 1024;

    /// <summary>Most git stderr read.</summary>
    public const int MaxStderrBytes = 64 * 1024;

    /// <summary>Runs git once from <paramref name="repoRoot" />. Repo-relative, forward-slash paths map to (oldest, newest) committer dates.</summary>
    public static IReadOnlyDictionary<string, (DateTimeOffset First, DateTimeOffset Last)> Load(string? repoRoot,
        Action<string>? log = null, string git = "git", TimeSpan? timeout = null)
    {
        var empty = new Dictionary<string, (DateTimeOffset, DateTimeOffset)>();
        if (string.IsNullOrEmpty(repoRoot) || !Directory.Exists(repoRoot)) return empty;
        var limit = timeout ?? Timeout;
        Process? proc = null;
        try
        {
            var psi = new ProcessStartInfo(git)
            {
                WorkingDirectory = repoRoot, RedirectStandardOutput = true, RedirectStandardError = true,
                RedirectStandardInput = true, UseShellExecute = false
            };
            foreach (var a in (string[])["log", "--format=%x00%cI", "--name-only", "--"]) psi.ArgumentList.Add(a);
            foreach (var p in Paths) psi.ArgumentList.Add(p);
            proc = Process.Start(psi);
            if (proc is null) return empty;
            proc.StandardInput.Close();
            using var cts = new CancellationTokenSource(limit);
            var p0 = proc;
            var outTask = ReadBoundedAsync(proc.StandardOutput.BaseStream, MaxStdoutBytes, () => Kill(p0), cts.Token);
            var errTask = ReadBoundedAsync(proc.StandardError.BaseStream, MaxStderrBytes, () => Kill(p0), cts.Token);
            (byte[] Data, bool Exceeded) stdout, stderr;
            try
            {
                Task.WhenAll(outTask, errTask).WaitAsync(limit + TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
                stdout = outTask.Result;
                stderr = errTask.Result;
            }
            catch (Exception e) when (e is OperationCanceledException or TimeoutException)
            {
                KillAndWait(proc, outTask, errTask);
                log?.Invoke("docs: git history timed out; page dates fall back to file times");
                return empty;
            }

            if (stdout.Exceeded || stderr.Exceeded)
            {
                KillAndWait(proc, outTask, errTask);
                log?.Invoke("docs: git produced too much output; page dates fall back to file times");
                return empty;
            }

            if (!proc.WaitForExit(2000))
            {
                KillAndWait(proc, outTask, errTask);
                log?.Invoke("docs: git history timed out; page dates fall back to file times");
                return empty;
            }

            if (proc.ExitCode != 0)
            {
                log?.Invoke("docs: git history unavailable; page dates fall back to file times");
                return empty;
            }

            return Parse(System.Text.Encoding.UTF8.GetString(stdout.Data));
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            log?.Invoke("docs: git not available; page dates fall back to file times");
            return empty;
        }
        finally
        {
            proc?.Dispose();
        }
    }

    /// <summary>Upper bound on waiting for a killed git (and its children) to exit before the fallback is returned.</summary>
    public static readonly TimeSpan Cleanup = TimeSpan.FromSeconds(5);

    /// <summary>Kills the process tree, waits (bounded by <see cref="Cleanup" />) for it to exit, then observes both readers.</summary>
    private static void KillAndWait(Process p, Task stdout, Task stderr)
    {
        Kill(p);
        try { p.WaitForExit((int)Cleanup.TotalMilliseconds); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
        DrainQuietly(stdout, stderr);
    }

    private static void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
    }

    private static void DrainQuietly(Task a, Task b)
    {
        try { Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); }
        catch (Exception) { /* killed or cancelled: the fallback applies */ }
    }

    /// <summary>
    ///     Reads at most <paramref name="limit" /> bytes. When more arrive it calls <paramref name="onLimit" /> (the caller kills
    ///     the process), stops reading and reports <c>Exceeded</c>. Cancellation surfaces as an exception.
    /// </summary>
    public static async Task<(byte[] Data, bool Exceeded)> ReadBoundedAsync(Stream stream, int limit, Action? onLimit, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (n == 0) return (ms.ToArray(), false);
            if (ms.Length + n > limit)
            {
                onLimit?.Invoke();
                return ([], true);
            }

            ms.Write(buffer, 0, n);
        }
    }

    /// <summary>
    ///     Parses <c>git log --format=%x00%cI --name-only</c> output (newest commit first): a NUL-prefixed ISO date line, then
    ///     the paths changed by that commit. Paths are normalized to forward slashes; malformed dates are skipped.
    /// </summary>
    public static IReadOnlyDictionary<string, (DateTimeOffset First, DateTimeOffset Last)> Parse(string output)
    {
        var map = new Dictionary<string, (DateTimeOffset First, DateTimeOffset Last)>(StringComparer.Ordinal);
        DateTimeOffset? current = null;
        foreach (var raw in output.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line[0] == '\0')
            {
                current = DateTimeOffset.TryParse(line[1..], System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var d) ? d : null;
                continue;
            }

            if (current is not { } when) continue;
            var path = line.Replace('\\', '/');
            // Newest first: the first time we see a path is its last change; later (older) sightings move First back.
            map[path] = map.TryGetValue(path, out var e) ? (when, e.Last) : (when, when);
        }

        return map;
    }
}
