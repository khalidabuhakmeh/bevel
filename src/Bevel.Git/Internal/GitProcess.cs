using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Bevel.Git.Internal;

/// <summary>Outcome of one process run. Never throws; every failure is a flag.</summary>
internal sealed class GitRunResult
{
    public int ExitCode { get; init; } = -1;
    public byte[] Stdout { get; init; } = [];
    public string Stderr { get; init; } = "";
    public bool TimedOut { get; init; }
    public bool NotFound { get; init; }
    public bool Truncated { get; init; }

    /// <summary>Stdout decoded as UTF-8.</summary>
    public string Text => Encoding.UTF8.GetString(Stdout);

    public bool Ok => ExitCode == 0 && !TimedOut && !NotFound && !Truncated;
}

/// <summary>
///     Runs an executable with bounded output and a timeout. Arguments go through <c>ArgumentList</c> (no shell quoting),
///     the process tree is killed on timeout or overflow, and git never prompts or takes optional locks.
/// </summary>
internal static class GitProcess
{
    private const int MaxStderrBytes = 64 * 1024;
    private static readonly TimeSpan Cleanup = TimeSpan.FromSeconds(5);

    public static GitRunResult Run(IReadOnlyList<string> args, string? workDir, TimeSpan timeout, long maxBytes, string executable = "git", string? stdin = null)
    {
        Process? proc = null;
        try
        {
            var psi = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                UseShellExecute = false, CreateNoWindow = true
            };
            if (!string.IsNullOrEmpty(workDir)) psi.WorkingDirectory = workDir;
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            psi.Environment["LC_ALL"] = "C";
            psi.Environment["GIT_OPTIONAL_LOCKS"] = "0";
            proc = Process.Start(psi);
            if (proc is null) return new GitRunResult { NotFound = true };
            using var cts = new CancellationTokenSource(timeout);
            var inTask = WriteStdinAsync(proc, stdin, cts.Token);
            var p0 = proc;
            var outTask = ReadBoundedAsync(proc.StandardOutput.BaseStream, maxBytes, () => Kill(p0), cts.Token);
            var errTask = ReadBoundedAsync(proc.StandardError.BaseStream, MaxStderrBytes, null, cts.Token);
            (byte[] Data, bool Exceeded) stdout, stderr;
            try
            {
                Task.WhenAll(outTask, errTask).WaitAsync(timeout + TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
                stdout = outTask.Result;
                stderr = errTask.Result;
            }
            catch (Exception e) when (e is OperationCanceledException or TimeoutException)
            {
                KillAndWait(proc, outTask, errTask);
                return new GitRunResult { TimedOut = true };
            }

            if (stdout.Exceeded)
            {
                KillAndWait(proc, outTask, errTask);
                return new GitRunResult { Truncated = true };
            }

            if (!proc.WaitForExit((int)Math.Min(int.MaxValue, Math.Max(2000, (long)timeout.TotalMilliseconds))))
            {
                KillAndWait(proc, outTask, errTask);
                return new GitRunResult { TimedOut = true };
            }

            return new GitRunResult
            {
                ExitCode = proc.ExitCode, Stdout = stdout.Data, Stderr = Encoding.UTF8.GetString(stderr.Data)
            };
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or PlatformNotSupportedException)
        {
            return new GitRunResult { NotFound = e is Win32Exception };
        }
        finally
        {
            proc?.Dispose();
        }
    }

    private static async Task WriteStdinAsync(Process p, string? text, CancellationToken ct)
    {
        try
        {
            if (!string.IsNullOrEmpty(text))
            {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                await p.StandardInput.BaseStream.WriteAsync(bytes, ct).ConfigureAwait(false);
                await p.StandardInput.BaseStream.FlushAsync(ct).ConfigureAwait(false);
            }
        }
        catch (Exception) { /* process exited early or cancelled */ }
        finally
        {
            try { p.StandardInput.Close(); }
            catch (Exception) { /* already closed */ }
        }
    }

    private static void KillAndWait(Process p, Task a, Task b)
    {
        Kill(p);
        try { p.WaitForExit((int)Cleanup.TotalMilliseconds); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { /* already gone */ }
        try { Task.WhenAll(a, b).WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); }
        catch (Exception) { /* killed or cancelled */ }
    }

    private static void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { /* already gone */ }
    }

    private static async Task<(byte[] Data, bool Exceeded)> ReadBoundedAsync(Stream stream, long limit, Action? onLimit, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        var buffer = new byte[64 * 1024];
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
}
