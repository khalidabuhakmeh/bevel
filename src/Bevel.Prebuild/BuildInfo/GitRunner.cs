using System.Diagnostics;

namespace Bevel.Prebuild.BuildInfo;

/// <summary>Runs git with a hard timeout; any failure yields null. Never throws.</summary>
internal static class GitRunner
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     Runs <c>git -C &lt;directory&gt; &lt;args&gt;</c> and returns stdout; null on a missing executable, non-zero
    ///     exit, timeout or any other error.
    /// </summary>
    public static async Task<string?> RunAsync(string directory, IReadOnlyList<string> args,
        string executable = "git", TimeSpan? timeout = null)
    {
        try
        {
            var psi = new ProcessStartInfo(executable)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8
            };
            psi.ArgumentList.Add("-C");
            psi.ArgumentList.Add(directory);
            foreach (var a in args) psi.ArgumentList.Add(a);
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";
            psi.Environment["GIT_OPTIONAL_LOCKS"] = "0";
            psi.Environment["LC_ALL"] = "C";

            using var process = Process.Start(psi);
            if (process is null) return null;
            process.StandardInput.Close();

            using var cts = new CancellationTokenSource(timeout ?? DefaultTimeout);
            var stdout = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = process.StandardError.ReadToEndAsync(cts.Token);
            try
            {
                await process.WaitForExitAsync(cts.Token);
                var output = await stdout;
                await stderr;
                return process.ExitCode == 0 ? output : null;
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(true); } catch { /* already gone */ }
                return null;
            }
        }
        catch (Exception)
        {
            return null;
        }
    }
}
