using Bevel.Prebuild;
using Bevel.Prebuild.BuildInfo;

// build-info is dispatched before any prebuild type is touched so Roslyn is never loaded in this mode.
if (args.Length > 0 && args[0] == "build-info") return await BuildInfoCommand.RunAsync(args[1..]);
return await RunPrebuildAsync(args);

static async Task<int> RunPrebuildAsync(string[] argv)
{
var parsed = ParseArguments(argv);
if (parsed is null) return 1;

try
{
    var result = await PrebuildEngine.RunAsync(parsed);
    if (result.DatasetNames.Count > 0)
        Console.WriteLine(
            $"Bevel.Prebuild: {(result.Regenerated ? "generated" : "up-to-date")} [{string.Join(", ", result.DatasetNames)}] -> {result.GeneratedFilePath}");
    foreach (var msg in result.Diagnostics)
        // Graph warnings and processor-reported diagnostics are already in MSBuild canonical form; print them verbatim.
        Console.WriteLine(BevelDiagnostic.IsCanonical(msg) ? msg : $"Bevel.Prebuild: {msg}");
    return 0;
}
catch (BevelDataGraphException ex)
{
    foreach (var d in ex.Diagnostics) Console.Error.WriteLine(d.ToString());
    return 1;
}
catch (PrebuildCompilationException ex)
{
    foreach (var err in ex.Errors) Console.Error.WriteLine(err);
    return 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"BevelPrebuild: error BEVEL001: {ex.Message}");
    return 1;
}
}

// --args-file <path>: key=value lines (key = option name without the leading dashes; split at the first '=', value is the
// rest verbatim, UTF-8). This is how MSBuild hands over values, so nothing ever passes through a shell or a command line.
// Explicit command-line arguments come after the file's and win.
static string[] ExpandArgsFile(string[] args)
{
    var expanded = new List<string>();
    var rest = new List<string>();
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] != "--args-file" || i + 1 >= args.Length)
        {
            rest.Add(args[i]);
            continue;
        }

        var content = File.ReadAllText(args[++i]);
        if (content.Length > 0 && content[0] == '\uFEFF') content = content[1..];
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.EndsWith('\r') ? raw[..^1] : raw;
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            expanded.Add("--" + line[..eq]);
            expanded.Add(line[(eq + 1)..]);
        }
    }

    return [.. expanded, .. rest];
}

static PrebuildOptions? ParseArguments(string[] args)
{
    args = ExpandArgsFile(args);
    string? projectDir = null;
    string? outputDir = null;
    var rootNs = "BevelGenerated";
    var interfaceName = "ISiteData";
    var className = "SiteData";
    var sources = new List<string>();
    var references = new List<string>();
    var force = false;
    var buildInfo = false;
    string? inputsFile = null;
    string? environment = null;
    string? secretsId = null;
    var runtimeAssets = new List<string>();
    var usings = new List<PrebuildUsing>();
    string? langVersion = null;
    string? nullable = null;
    string? defineConstants = null;

    for (var i = 0; i < args.Length; i++)
    {
        var arg = args[i];

        string NextValue()
        {
            return i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for '{arg}'.");
        }

        switch (arg)
        {
            case "--project-dir":
                projectDir = NextValue();
                break;
            case "--output-dir":
                outputDir = NextValue();
                break;
            case "--namespace":
                rootNs = NextValue();
                break;
            case "--interface-name":
                interfaceName = NextValue();
                break;
            case "--class-name":
                className = NextValue();
                break;
            case "--sources-file":
                var srcFile = NextValue();
                if (File.Exists(srcFile))
                    sources.AddRange(File.ReadAllLines(srcFile).Where(static l => !string.IsNullOrWhiteSpace(l)));
                break;
            case "--references-file":
                var refFile = NextValue();
                if (File.Exists(refFile))
                    references.AddRange(File.ReadAllLines(refFile).Where(static l => !string.IsNullOrWhiteSpace(l)));
                break;
            case "--environment":
                environment = NextValue();
                break;
            case "--user-secrets-id":
                secretsId = NextValue();
                break;
            case "--runtime-assets-file":
                var raFile = NextValue();
                if (File.Exists(raFile))
                    runtimeAssets.AddRange(File.ReadAllLines(raFile).Where(static l => !string.IsNullOrWhiteSpace(l)));
                break;
            case "--usings-file":
                var usingsFile = NextValue();
                if (File.Exists(usingsFile))
                    usings.AddRange(File.ReadAllLines(usingsFile).Select(PrebuildUsing.Parse).OfType<PrebuildUsing>());
                break;
            case "--lang-version":
                langVersion = NextValue();
                break;
            case "--nullable":
                nullable = NextValue();
                break;
            case "--define-constants":
                defineConstants = NextValue();
                break;
            case "--inputs-file":
                inputsFile = NextValue();
                break;
            case "--bevel-build-info":
                buildInfo = !string.Equals(NextValue(), "false", StringComparison.OrdinalIgnoreCase);
                break;
            case "--force":
                force = true;
                break;
        }
    }

    if (string.IsNullOrWhiteSpace(projectDir) || string.IsNullOrWhiteSpace(outputDir))
    {
        Console.Error.WriteLine(
            "Usage: Bevel.Prebuild --project-dir <dir> --output-dir <dir> [--namespace <ns>] [--sources-file <file>] [--references-file <file>] [--force]");
        return null;
    }

    return new PrebuildOptions
    {
        ProjectDirectory = projectDir,
        OutputDirectory = outputDir,
        RootNamespace = rootNs,
        InterfaceName = interfaceName,
        ClassName = className,
        SourceFiles = sources,
        ReferencePaths = references,
        Force = force,
        BuildInfoEnabled = buildInfo,
        InputsFile = string.IsNullOrWhiteSpace(inputsFile) ? null : inputsFile,
        EnvironmentName = environment,
        UserSecretsId = secretsId,
        RuntimeAssetPaths = runtimeAssets,
        Usings = usings,
        LangVersion = langVersion,
        Nullable = nullable,
        DefineConstants = defineConstants
    };
}
