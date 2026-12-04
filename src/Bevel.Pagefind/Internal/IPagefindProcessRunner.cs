namespace Bevel.Pagefind.Internal;

/// <summary>Result of a Pagefind process run.</summary>
/// <param name="ExitCode">Process exit code; -1 when timed out.</param>
/// <param name="TimedOut">The timeout elapsed and the process tree was killed.</param>
/// <param name="StderrTail">Last 20 stderr lines, each cut to 500 characters.</param>
internal sealed record PagefindRunResult(int ExitCode, bool TimedOut, IReadOnlyList<string> StderrTail);

/// <summary>Runs an executable without a shell. Abstracted so the export step can be tested with a fake.</summary>
internal interface IPagefindProcessRunner
{
    /// <summary>Runs <paramref name="executable"/>; caller cancellation throws <see cref="OperationCanceledException"/>.</summary>
    Task<PagefindRunResult> RunAsync(string executable, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);
}
