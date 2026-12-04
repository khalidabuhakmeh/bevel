namespace Bevel.Prebuild;

/// <summary>One MSBuild <c>Using</c> item: a namespace, a static type, or an alias.</summary>
/// <param name="Include">Namespace or type name.</param>
/// <param name="Alias">Alias name, or null.</param>
/// <param name="IsStatic">True for <c>global using static</c>.</param>
public sealed record PrebuildUsing(string Include, string? Alias = null, bool IsStatic = false)
{
    /// <summary>The <c>global using</c> directive for this item.</summary>
    public string ToDirective()
    {
        return Alias is { Length: > 0 }
            ? $"global using {Alias} = {Include};"
            : IsStatic
                ? $"global using static {Include};"
                : $"global using {Include};";
    }

    /// <summary>Parses one line of the usings file: <c>Include|Alias|Static</c>.</summary>
    public static PrebuildUsing? Parse(string line)
    {
        var parts = line.Split('|');
        return string.IsNullOrWhiteSpace(parts[0])
            ? null
            : new PrebuildUsing(parts[0].Trim(),
                parts.Length > 1 && parts[1].Trim().Length > 0 ? parts[1].Trim() : null,
                parts.Length > 2 && string.Equals(parts[2].Trim(), "true", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class PrebuildOptions
{
    public required string ProjectDirectory { get; init; }
    public required string OutputDirectory { get; init; }
    public string RootNamespace { get; init; } = "BevelGenerated";
    public string InterfaceName { get; init; } = "ISiteData";
    public string ClassName { get; init; } = "SiteData";
    public IReadOnlyList<string> SourceFiles { get; init; } = [];
    public IReadOnlyList<string> ReferencePaths { get; init; } = [];
    public bool Force { get; init; }

    /// <summary>
    ///     True when MSBuild generates <c>Data.Build</c> (BevelBuildInfo=true): a dataset named <c>Build</c> then fails
    ///     with BEVEL125.
    /// </summary>
    public bool BuildInfoEnabled { get; init; }

    /// <summary>Test hook: called with a step name during output promotion; throwing simulates an interruption.</summary>
    internal Action<string>? FailurePoint { get; init; }

    /// <summary>
    ///     When set, the files and directories read by the loaders are written here after a successful run, one absolute
    ///     path per line, so MSBuild can use them as incremental inputs.
    /// </summary>
    public string? InputsFile { get; init; }

    /// <summary>
    ///     The project's global usings (MSBuild <c>@(Using)</c>, including the SDK's implicit usings), applied to Data
    ///     code like the main compilation.
    /// </summary>
    public IReadOnlyList<PrebuildUsing> Usings { get; init; } = [];

    /// <summary>The project's <c>LangVersion</c> (empty: latest).</summary>
    public string? LangVersion { get; init; }

    /// <summary>
    ///     The project's <c>Nullable</c> setting (<c>enable</c>, <c>disable</c>, <c>warnings</c>, <c>annotations</c>);
    ///     empty: enable.
    /// </summary>
    public string? Nullable { get; init; }

    /// <summary>The project's <c>DefineConstants</c> (semicolon separated), so <c>#if</c> in Data code matches the real build.</summary>
    public string? DefineConstants { get; init; }

    /// <summary>Fallback environment name (MSBuild BevelEnvironment); ASPNETCORE_ENVIRONMENT / DOTNET_ENVIRONMENT win.</summary>
    public string? EnvironmentName { get; init; }

    /// <summary>The project's UserSecretsId, if any.</summary>
    public string? UserSecretsId { get; init; }

    /// <summary>Directory containing <c>{UserSecretsId}/secrets.json</c>. Defaults to the standard per-user location.</summary>
    public string? UserSecretsRoot { get; init; }

    /// <summary>Runtime (implementation + native) assets of the project's packages, used by the prebuild load context.</summary>
    public IReadOnlyList<string> RuntimeAssetPaths { get; init; } = [];
}

public sealed record LoadedDataSet(
    string PropertyName,
    Type DataType,
    object? Value)
{
    /// <summary>[Reference] members of this dataset's items (stored as keys in the snapshot).</summary>
    internal IReadOnlyList<RefBinding> Bindings { get; init; } = [];

    /// <summary>Set for datasets built from a [Group] member; the generated site data exposes the generated group type.</summary>
    internal GroupInfo? Group { get; init; }

    /// <summary>Type declaring the dataset (the [DataSource] record or the loader); used to locate diagnostics.</summary>
    internal Type? DeclaringType { get; init; }

    /// <summary>Source location of <see cref="DeclaringType" />, when known.</summary>
    internal (string File, int Line, int Col)? Location { get; init; }
}

public sealed record PrebuildResult(
    bool Regenerated,
    string GeneratedFilePath,
    IReadOnlyList<string> DatasetNames,
    IReadOnlyList<string> Diagnostics);
