using System.Diagnostics;
using System.Reflection;

namespace Bevel.BuildTasks;

/// <summary>Stops a process and the processes it started (the tool may spawn git, a loader's children, ...).</summary>
public static class ProcessTreeKiller
{
    public enum Strategy { KillTree, TaskKill, KillSingle }

    /// <summary>Process.Kill(bool) exists on .NET Core 3.0+; on .NET Framework Windows has taskkill /T; otherwise only the direct process can be stopped.</summary>
    public static Strategy Choose(bool hasKillTree, bool windows) =>
        hasKillTree ? Strategy.KillTree : windows ? Strategy.TaskKill : Strategy.KillSingle;

    private static readonly MethodInfo? KillTree = typeof(Process).GetMethod("Kill", [typeof(bool)]);

    public static void Kill(Process process)
    {
        try
        {
            if (process.HasExited) return;
            var windows = Path.DirectorySeparatorChar == '\\';
            switch (Choose(KillTree is not null, windows))
            {
                case Strategy.KillTree:
                    KillTree!.Invoke(process, [true]);
                    return;
                case Strategy.TaskKill:
                    // Absolute System32 path: never resolved through PATH or the working directory.
                    var taskkill = Path.Combine(Environment.SystemDirectory, "taskkill.exe");
                    if (File.Exists(taskkill))
                    {
                        using var tk = Process.Start(new ProcessStartInfo(taskkill, $"/T /F /PID {process.Id}")
                            { UseShellExecute = false, CreateNoWindow = true });
                        tk?.WaitForExit(10_000);
                        return;
                    }

                    break;
            }

            process.Kill();
        }
        catch
        {
            // Already exited, or access denied: nothing more can be done.
        }
    }
}
