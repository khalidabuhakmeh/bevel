using System.Diagnostics;
using System.Reflection;
using System.Text;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Bevel.BuildTasks;

/// <summary>
///     Runs the Bevel.Prebuild tool as <c>dotnet &lt;ToolAssembly&gt; [Command] --args-file &lt;ArgsFile&gt;</c> with
///     <c>UseShellExecute=false</c>: no /bin/sh, no cmd.exe, so paths (and everything else) can never be interpreted as shell syntax.
///     Output goes through MSBuild logging; lines in canonical <c>file(line,col): error CODE: text</c> form are logged as real
///     errors and warnings (as Exec does), so BEVEL diagnostics keep their codes and locations.
/// </summary>
public sealed class BevelRunTool : Microsoft.Build.Utilities.Task, ICancelableTask
{
    private readonly object _gate = new();
    private Process? _process;
    private volatile bool _cancelled;

    /// <summary>The tool's .dll, run through the dotnet host.</summary>
    public string? ToolAssembly { get; set; }

    /// <summary>Test seam: a program run directly instead of <see cref="ToolAssembly" /> (resolved via PATH, no shell).</summary>
    public string? Executable { get; set; }

    /// <summary>Optional sub-command passed first, e.g. <c>build-info</c>.</summary>
    public string? Command { get; set; }

    /// <summary>Optional single extra argument after <see cref="Command" /> (a dedicated parameter, so a value containing ';' is never split).</summary>
    public string? Value { get; set; }

    /// <summary>Extra environment variables for the child process, as NAME=VALUE.</summary>
    public string[]? EnvironmentVariables { get; set; }

    /// <summary>File holding key=value lines; passed as <c>--args-file &lt;path&gt;</c>.</summary>
    public string? ArgsFile { get; set; }

    public string? WorkingDirectory { get; set; }

    /// <summary>Importance of ordinary stdout lines (default normal). Canonical errors/warnings are always logged as such.</summary>
    public string StandardOutputImportance { get; set; } = "Normal";

    public string StandardErrorImportance { get; set; } = "High";

    /// <summary>When true a non-zero exit code is not an error (the caller inspects <see cref="ExitCode" />).</summary>
    public bool IgnoreExitCode { get; set; }

    [Output] public int ExitCode { get; set; } = -1;

    public void Cancel()
    {
        _cancelled = true;
        lock (_gate)
        {
            if (_process is not null) ProcessTreeKiller.Kill(_process);
        }
    }

    public override bool Execute()
    {
        if (string.IsNullOrEmpty(Executable) && string.IsNullOrEmpty(ToolAssembly))
        {
            Log.LogError("BevelRunTool: ToolAssembly or Executable is required.");
            return false;
        }

        var windows = Path.DirectorySeparatorChar == '\\';
        var args = new List<string>();
        string file;
        if (!string.IsNullOrEmpty(Executable)) file = Executable!;
        else
        {
            var host = DotnetHost.Resolve(Environment.GetEnvironmentVariable, File.Exists, windows);
            if (host is null)
            {
                Log.LogError(null, "BEVEL126", null, null, 0, 0, 0, 0,
                    "Could not find the dotnet host to run '{0}'. Set DOTNET_HOST_PATH or DOTNET_ROOT to an absolute path, or install the .NET SDK in a standard location. Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel126/",
                    Path.GetFileName(ToolAssembly));
                return false;
            }

            file = host;
            args.Add(ToolAssembly!);
        }

        if (!string.IsNullOrEmpty(Command)) args.Add(Command!);
        if (!string.IsNullOrEmpty(Value)) args.Add(Value!);
        if (!string.IsNullOrEmpty(ArgsFile))
        {
            args.Add("--args-file");
            args.Add(ArgsFile!);
        }

        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        if (!string.IsNullOrEmpty(WorkingDirectory)) psi.WorkingDirectory = WorkingDirectory!;
        SetArguments(psi, args);
        if (EnvironmentVariables is not null)
            foreach (var kv in EnvironmentVariables)
            {
                var eq = kv.IndexOf('=');
                if (eq > 0) psi.EnvironmentVariables[kv.Substring(0, eq)] = kv.Substring(eq + 1);
            }

        Log.LogMessage(MessageImportance.Low, "bevel: {0} {1}", file, CommandLineQuoting.Join(args));

        var outImportance = ParseImportance(StandardOutputImportance, MessageImportance.Normal);
        var errImportance = ParseImportance(StandardErrorImportance, MessageImportance.High);

        try
        {
            using var process = new Process { StartInfo = psi };
            process.OutputDataReceived += (_, e) => LogLine(e.Data, outImportance);
            process.ErrorDataReceived += (_, e) => LogLine(e.Data, errImportance);
            lock (_gate)
            {
                if (_cancelled) return false;
                process.Start();
                _process = process;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.WaitForExit();
            ExitCode = process.ExitCode;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.LogError($"BevelRunTool: could not start '{Path.GetFileName(file)}': {ex.Message}");
            return false;
        }
        finally
        {
            lock (_gate) _process = null;
        }

        if (_cancelled) return false;
        if (ExitCode != 0 && !IgnoreExitCode && !Log.HasLoggedErrors)
            Log.LogError($"BevelRunTool: the tool exited with code {ExitCode}.");
        return !Log.HasLoggedErrors;
    }

    private void LogLine(string? line, MessageImportance importance)
    {
        if (string.IsNullOrEmpty(line)) return;
        lock (_gate) Log.LogMessageFromText(line, importance);
    }

    private static MessageImportance ParseImportance(string? value, MessageImportance fallback) =>
        Enum.TryParse(value, true, out MessageImportance i) ? i : fallback;

    /// <summary>ArgumentList (no quoting needed at all) where the runtime has it, else CommandLineToArgvW-style quoting.</summary>
    private static void SetArguments(ProcessStartInfo psi, List<string> args)
    {
        var list = typeof(ProcessStartInfo).GetProperty("ArgumentList", BindingFlags.Public | BindingFlags.Instance);
        if (list?.GetValue(psi) is ICollection<string> collection)
        {
            foreach (var a in args) collection.Add(a);
            return;
        }

        psi.Arguments = CommandLineQuoting.Join(args);
    }
}
