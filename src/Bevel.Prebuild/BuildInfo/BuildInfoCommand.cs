using System.Text;

namespace Bevel.Prebuild.BuildInfo;

/// <summary>
///     <c>Bevel.Prebuild build-info</c>: gathers git / CI / MSBuild facts and writes <c>BevelBuildInfo.g.cs</c> only when
///     its bytes change (so an unchanged build keeps <c>CoreCompile</c> skipped). Gathering failures never fail the build.
///     Deliberately independent of Roslyn.
/// </summary>
internal static class BuildInfoCommand
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static async Task<int> RunAsync(string[] args, TextWriter? output = null, string gitExecutable = "git",
        IReadOnlyDictionary<string, string?>? environment = null)
    {
        output ??= Console.Out;
        var o = ParseArgs(args);
        if (o.Error is not null)
        {
            output.WriteLine($"bevel: build info: {o.Error}");
            return 1;
        }

        try
        {
            o = o with
            {
                Namespace = BuildInfoEmitter.SanitizeNamespace(o.Namespace),
                InterfaceName = BuildInfoEmitter.SanitizeIdentifier(o.InterfaceName),
                ClassName = BuildInfoEmitter.SanitizeIdentifier(o.ClassName),
                BevelVersion = string.IsNullOrWhiteSpace(o.BevelVersion) ? ToolVersion() : o.BevelVersion
            };
            var env = environment ?? ReadEnvironment();
            var model = await BuildModelAsync(o, env, gitExecutable, output);
            var text = BuildInfoEmitter.Emit(model, o.Namespace, o.InterfaceName, o.ClassName);
            WriteIfChanged(o.OutputFile!, text);
        }
        catch (Exception ex)
        {
            // A non-zero exit tells the MSBuild target to compile its Enabled=false fallback (it replaces any older file),
            // so a failure here never fails the build and never leaves stale metadata compiled as current.
            output.WriteLine($"bevel: build info: could not generate ({ex.GetType().Name})");
            return 1;
        }

        return 0;
    }

    internal static async Task<BuildInfoModel> BuildModelAsync(Options o, IReadOnlyDictionary<string, string?> env,
        string gitExecutable, TextWriter output)
    {
        if (!o.Enabled)
            return new BuildInfoModel(false, BevelVersion: o.BevelVersion, SdkVersion: o.SdkVersion,
                TargetFramework: o.TargetFramework);

        var dir = o.ProjectDir ?? Directory.GetCurrentDirectory();
        var logTask = GitRunner.RunAsync(dir, ["log", "-1", "--format=%H%x00%cI%x00%an%x00%s"], gitExecutable);
        var describeTask = GitRunner.RunAsync(dir, ["describe", "--tags", "--long", "--dirty", "--always"], gitExecutable);
        var branchTask = GitRunner.RunAsync(dir, ["rev-parse", "--abbrev-ref", "HEAD"], gitExecutable);
        var remoteTask = GitRunner.RunAsync(dir, ["config", "--get", "remote.origin.url"], gitExecutable);
        await Task.WhenAll(logTask, describeTask, branchTask, remoteTask);

        var log = GitOutputParser.ParseLog(logTask.Result);
        if (log is null) output.WriteLine("bevel: build info: git unavailable (no commit information)");
        var (tag, since, dirty) = GitOutputParser.ParseDescribe(describeTask.Result);

        var git = (log ?? GitModel.Empty) with
        {
            Tag = tag,
            CommitsSinceTag = since,
            IsDirty = dirty,
            Branch = GitOutputParser.ParseBranch(branchTask.Result)
        };

        // Hash precedence: git, then the CI commit, then SourceRevisionId (only when it looks like a hash; it may carry
        // a "+metadata" suffix). CommitUrl is built from whichever hash wins.
        var ciEnv = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in CiDetector.AllowedVariables)
            if (env.TryGetValue(name, out var v)) ciEnv[name] = v;
        var ci = CiDetector.Detect(ciEnv);
        git = CiDetector.Merge(git, ci);

        var rev = o.SourceRevisionId?.Split('+')[0].Trim();
        if (git.Hash is null && GitOutputParser.IsHash(rev)) git = git with { Hash = rev!.ToLowerInvariant() };

        // Git remote first, then the MSBuild RepositoryUrl. Never logged.
        var repoUrl = RepositoryUrlNormalizer.Normalize(remoteTask.Result?.Trim())
                      ?? RepositoryUrlNormalizer.Normalize(o.RepositoryUrl);

        return new BuildInfoModel(true, Blank(o.Version), Blank(o.InformationalVersion), git, ci?.Ci, repoUrl,
            o.BevelVersion, o.SdkVersion, o.TargetFramework);
    }

    /// <summary>Version of the Bevel package that shipped this tool (it is versioned together with the runtime).</summary>
    private static string? ToolVersion() =>
        typeof(BuildInfoCommand).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()
            ?.InformationalVersion.Split('+')[0];

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static Dictionary<string, string?> ReadEnvironment()
    {
        var d = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var name in CiDetector.AllowedVariables) d[name] = Environment.GetEnvironmentVariable(name);
        return d;
    }

    /// <summary>Writes <paramref name="text" /> only if the bytes differ; temp file + atomic replace.</summary>
    internal static bool WriteIfChanged(string path, string text)
    {
        var bytes = Utf8NoBom.GetBytes(text);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return false;

        var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }

        return true;
    }

    internal sealed record Options
    {
        public bool Enabled { get; init; } = true;
        public string? ProjectDir { get; init; }
        public string? OutputFile { get; init; }
        public string Namespace { get; init; } = "BevelGenerated";
        public string InterfaceName { get; init; } = "ISiteData";
        public string ClassName { get; init; } = "SiteData";
        public string? Version { get; init; }
        public string? InformationalVersion { get; init; }
        public string? SourceRevisionId { get; init; }
        public string? SdkVersion { get; init; }
        public string? TargetFramework { get; init; }
        public string? BevelVersion { get; init; }
        public string? RepositoryUrl { get; init; }
        public string? Error { get; init; }
    }

    /// <summary>
    ///     Parses command-line arguments. <c>--args-file &lt;path&gt;</c> is read first; other arguments override it.
    /// </summary>
    internal static Options ParseArgs(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] != "--args-file") continue;
            if (i + 1 >= args.Length) return o with { Error = "missing value for '--args-file'" };
            try
            {
                o = ApplyArgsFile(o, File.ReadAllText(args[i + 1]));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return o with { Error = "cannot read the arguments file" };
            }
        }

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal) || arg == "--args-file")
            {
                if (arg == "--args-file") i++;
                continue;
            }

            if (i + 1 >= args.Length) return o with { Error = $"missing value for '{arg}'" };
            o = Apply(o, arg[2..], args[++i]);
        }

        return string.IsNullOrWhiteSpace(o.OutputFile) ? o with { Error = "--output-file is required" } : o;
    }

    /// <summary>
    ///     Arguments file format: UTF-8, one <c>key=value</c> per line (keys are the option names without <c>--</c>).
    ///     The key ends at the first <c>=</c>; the value is the rest of the line verbatim (quotes, <c>=</c>, spaces and
    ///     Unicode are literal; nothing is trimmed or unquoted). A BOM, blank lines and lines without <c>=</c> are ignored.
    ///     Values never contain a line break: the writer replaces them.
    /// </summary>
    internal static Options ApplyArgsFile(Options o, string content)
    {
        if (content.Length > 0 && content[0] == '\uFEFF') content = content[1..];
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            o = Apply(o, line[..eq], line[(eq + 1)..]);
        }

        return o;
    }

    private static Options Apply(Options o, string key, string v) => key switch
    {
        "enabled" => o with { Enabled = !string.Equals(v, "false", StringComparison.OrdinalIgnoreCase) },
        "project-dir" => o with { ProjectDir = v },
        "output-file" => o with { OutputFile = v },
        "namespace" => o with { Namespace = v },
        "interface-name" => o with { InterfaceName = v },
        "class-name" => o with { ClassName = v },
        "version" => o with { Version = v },
        "informational-version" => o with { InformationalVersion = v },
        "source-revision-id" => o with { SourceRevisionId = v },
        "sdk-version" => o with { SdkVersion = v },
        "target-framework" => o with { TargetFramework = v },
        "bevel-version" => o with { BevelVersion = v },
        "repository-url" => o with { RepositoryUrl = v },
        _ => o
    };
}
