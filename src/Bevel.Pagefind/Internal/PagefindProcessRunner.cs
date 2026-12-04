using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Bevel.Pagefind.Internal;

/// <summary>Runs a process via <c>ArgumentList</c> (no shell) in an empty temp directory with <c>PAGEFIND_*</c> variables removed.</summary>
internal sealed class PagefindProcessRunner(ILogger<PagefindProcessRunner> logger) : IPagefindProcessRunner
{
    internal const int StderrTailLines = 20;
    internal const int MaxLineLength = 500;

    public async Task<PagefindRunResult> RunAsync(string executable, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "bevel-pagefind-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var psi = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                CreateNoWindow = true,
                WorkingDirectory = workDir,
            };
            foreach (var a in arguments) psi.ArgumentList.Add(a);
            ScrubEnvironment(psi.Environment, OperatingSystem.IsWindows());

            var tail = new Queue<string>();
            using var process = new Process { StartInfo = psi };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null) logger.LogInformation(Diagnostics.OutputEvent, "pagefind: {Line}", e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                logger.LogWarning(Diagnostics.OutputEvent, "pagefind: {Line}", e.Data);
                lock (tail)
                {
                    tail.Enqueue(Truncate(e.Data));
                    while (tail.Count > StderrTailLines) tail.Dequeue();
                }
            };

            process.Start();
            process.StandardInput.Close();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
            try
            {
                await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
                process.WaitForExit(); // flush the async output readers
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                if (cancellationToken.IsCancellationRequested) throw;
                lock (tail) return new PagefindRunResult(-1, true, tail.ToArray());
            }

            lock (tail) return new PagefindRunResult(process.ExitCode, false, tail.ToArray());
        }
        finally
        {
            try { Directory.Delete(workDir, true); } catch (Exception ex) { logger.LogDebug(ex, "Could not delete {Dir}", workDir); }
        }
    }

    /// <summary>Removes every <c>PAGEFIND_*</c> variable (case-insensitive when <paramref name="caseInsensitive"/>, as on Windows).</summary>
    internal static void ScrubEnvironment(IDictionary<string, string?> env, bool caseInsensitive)
    {
        var cmp = caseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var key in env.Keys.Where(k => k.StartsWith("PAGEFIND_", cmp)).ToList()) env.Remove(key);
    }

    internal static string Truncate(string line) => line.Length <= MaxLineLength ? line : line[..MaxLineLength];

    private void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
        catch (Exception ex) { logger.LogDebug(ex, "Kill failed"); }
    }
}
