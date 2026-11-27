namespace Strop.Prebuild;

public sealed class PrebuildOptions
{
    public required string ProjectDirectory { get; init; }
    public required string OutputDirectory { get; init; }
    public string RootNamespace { get; init; } = "StropGenerated";
    public string InterfaceName { get; init; } = "ISiteData";
    public string ClassName { get; init; } = "SiteData";
    public IReadOnlyList<string> SourceFiles { get; init; } = [];
    public IReadOnlyList<string> ReferencePaths { get; init; } = [];
    public bool Force { get; init; }

    /// <summary>Fallback environment name (MSBuild StropEnvironment); ASPNETCORE_ENVIRONMENT / DOTNET_ENVIRONMENT win.</summary>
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
    /// <summary>[StropReference] members of this dataset's items (stored as keys in the snapshot).</summary>
    internal IReadOnlyList<RefBinding> Bindings { get; init; } = [];

    /// <summary>Set for datasets built from a [Group] member; the generated site data exposes the generated group type.</summary>
    internal GroupInfo? Group { get; init; }

    /// <summary>Type declaring the dataset (the [StropDataSource] record or the loader); used to locate diagnostics.</summary>
    internal Type? DeclaringType { get; init; }

    /// <summary>Source location of <see cref="DeclaringType"/>, when known.</summary>
    internal (string File, int Line, int Col)? Location { get; init; }
}

public sealed record PrebuildResult(
    bool Regenerated,
    string GeneratedFilePath,
    IReadOnlyList<string> DatasetNames,
    IReadOnlyList<string> Diagnostics);
