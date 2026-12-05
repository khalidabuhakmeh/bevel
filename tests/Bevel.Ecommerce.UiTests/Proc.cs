using System.Diagnostics;
using System.Text;

namespace Bevel.Ecommerce.UiTests;

public sealed record ProcResult(int ExitCode, string Output);

/// <summary>
/// Runs a child process with redirected output and can never hang the caller: the wait is bounded
/// (the whole process tree is killed on timeout) and, once the child exits, draining stdout/stderr is bounded too,
/// because a grandchild that inherited the pipes (build server, compiler server, backgrounded tool) keeps them open
/// after the child is gone and ReadToEnd would then never reach EOF.
/// </summary>
public static class Proc
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan DefaultDrainGrace = TimeSpan.FromSeconds(15);

    /// <summary>`dotnet build` options so no MSBuild node or compiler server outlives the call (-nodeReuse is an MSBuild switch).</summary>
    public const string NoBuildServers = "--disable-build-servers -nodeReuse:false";

    /// <summary>`dotnet run` accepts only --disable-build-servers (it does not forward MSBuild switches); use with --no-build.</summary>
    public const string RunNoBuildServers = "--disable-build-servers";

    /// <summary>Throws on a non-zero exit code (a timeout counts as failure).</summary>
    public static async Task<ProcResult> RunAsync(string file, string args, string cwd, Dictionary<string, string> env,
        TimeSpan? timeout = null, TimeSpan? drainGrace = null)
    {
        var r = await TryRunAsync(file, args, cwd, env, timeout, drainGrace);
        if (r.ExitCode != 0) throw new InvalidOperationException($"`{file} {args}` failed ({r.ExitCode}):\n{r.Output}");
        return r;
    }

    public static async Task<ProcResult> TryRunAsync(string file, string args, string cwd, Dictionary<string, string> env,
        TimeSpan? timeout = null, TimeSpan? drainGrace = null)
    {
        var psi = new ProcessStartInfo(file, args) { WorkingDirectory = cwd, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var (k, v) in env) psi.Environment[k] = v;
        using var p = Process.Start(psi)!;
        var sb = new StringBuilder();
        var o = Pump(p.StandardOutput, sb);
        var e = Pump(p.StandardError, sb);

        using var cts = new CancellationTokenSource(timeout ?? DefaultTimeout);
        var note = "";
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            await p.WaitForExitAsync(CancellationToken.None);
            note = $"\n[Proc: timed out after {timeout ?? DefaultTimeout} - process tree killed]";
        }

        await Task.WhenAny(Task.WhenAll(o, e), Task.Delay(drainGrace ?? DefaultDrainGrace));
        if (!(o.IsCompleted && e.IsCompleted))
            note += $"\n[Proc: output pipes still open {drainGrace ?? DefaultDrainGrace} after exit (inherited by a lingering child) - continuing with partial output]";

        string output;
        lock (sb) output = sb.ToString() + note;
        return new ProcResult(note.Contains("timed out") ? -1 : p.ExitCode, output);
    }

    private static Task Pump(StreamReader reader, StringBuilder sink) => Task.Run(async () =>
    {
        var buf = new char[4096];
        int n;
        try { while ((n = await reader.ReadAsync(buf)) > 0) lock (sink) sink.Append(buf, 0, n); }
        catch (ObjectDisposedException) { }
        catch (IOException) { }
    });
}
