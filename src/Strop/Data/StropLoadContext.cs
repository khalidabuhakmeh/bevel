using System.Text.Json;
using System.Xml.Linq;
using Markdig;
using Microsoft.Extensions.Configuration;
using YamlDotNet.Serialization;

namespace Strop;

/// <summary>
/// Execution context passed to <see cref="IStropDataLoader"/> instances during the prebuild stage.
/// Provides path resolution, built-in JSON/YAML/Markdown/XML loaders, and access to previously loaded datasets.
/// </summary>
public sealed class StropLoadContext
{
    private readonly Dictionary<string, object?> _datasets = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _inputFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _diagnostics = [];

    private static readonly IServiceProvider EmptyServices = new EmptyServiceProvider();

    /// <summary>Creates a context rooted at <paramref name="contentRootPath"/>.</summary>
    public StropLoadContext(string contentRootPath)
        : this(contentRootPath, null, null, null)
    {
    }

    /// <summary>Creates a context with configuration, environment name and services.</summary>
    public StropLoadContext(
        string contentRootPath,
        IConfiguration? configuration,
        string? environmentName,
        IServiceProvider? services)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);
        ContentRootPath = Path.GetFullPath(contentRootPath);
        Configuration = configuration ?? new ConfigurationBuilder().Build();
        EnvironmentName = string.IsNullOrWhiteSpace(environmentName) ? "Production" : environmentName;
        Services = services ?? EmptyServices;
    }

    /// <summary>
    /// Build-time configuration (appsettings.json, appsettings.{Environment}.json, user secrets, environment variables).
    /// </summary>
    public IConfiguration Configuration { get; }

    /// <summary>
    /// Environment the prebuild runs in (e.g. <c>Development</c>, <c>Production</c>).
    /// </summary>
    public string EnvironmentName { get; }

    /// <summary>
    /// Service provider scoped to the loader currently executing (empty when no startup is configured).
    /// </summary>
    public IServiceProvider Services { get; internal set; }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }

    /// <summary>
    /// Root directory of the ASP.NET Core project being built.
    /// </summary>
    public string ContentRootPath { get; }

    /// <summary>
    /// Files read through context helpers (or registered manually) for incremental prebuild tracking.
    /// </summary>
    public IReadOnlyCollection<string> InputFiles => _inputFiles;

    /// <summary>
    /// Informational messages recorded by loaders during prebuild.
    /// </summary>
    public IReadOnlyList<string> Diagnostics => _diagnostics;

    /// <summary>
    /// Resolves a path relative to <see cref="ContentRootPath"/>.
    /// </summary>
    public string ResolvePath(string relativeOrAbsolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeOrAbsolutePath);
        return Path.IsPathRooted(relativeOrAbsolutePath)
            ? Path.GetFullPath(relativeOrAbsolutePath)
            : Path.GetFullPath(Path.Combine(ContentRootPath, relativeOrAbsolutePath));
    }

    /// <summary>Records a file as an input of the data build so it is tracked for changes.</summary>
    public void RegisterInputFile(string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            _inputFiles.Add(Path.GetFullPath(path));
        }
    }

    /// <summary>Writes a diagnostic message to the data build log.</summary>
    public void Log(string message)
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            _diagnostics.Add(message);
        }
    }

    /// <summary>
    /// Retrieves a dataset produced by an earlier loader (combine with <see cref="StropDependsOnAttribute"/>).
    /// </summary>
    public T Get<T>(string datasetName)
    {
        if (!_datasets.TryGetValue(datasetName, out var value))
        {
            throw new KeyNotFoundException(
                $"Dataset '{datasetName}' has not been loaded yet. Ensure this loader declares [StropDependsOn(\"{datasetName}\")].");
        }

        if (value is T typed)
        {
            return typed;
        }

        throw new InvalidCastException(
            $"Dataset '{datasetName}' is of type '{value?.GetType().FullName ?? "null"}', not '{typeof(T).FullName}'.");
    }

    /// <summary>Gets an already loaded dataset by name; returns <see langword="false"/> if it is not available.</summary>
    public bool TryGet<T>(string datasetName, out T? value)
    {
        if (_datasets.TryGetValue(datasetName, out var raw) && raw is T typed)
        {
            value = typed;
            return true;
        }

        value = default;
        return false;
    }

    internal void Set(string datasetName, object? value)
    {
        _datasets[datasetName] = value;
    }

    /// <summary>Reads and deserializes a JSON file relative to the content root.</summary>
    public Task<T> ReadJsonAsync<T>(string relativePath, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Json.LoadAsync<T>(fullPath, options, cancellationToken);
    }

    /// <summary>Reads and deserializes every matching JSON file in a directory.</summary>
    public Task<IReadOnlyList<T>> ReadJsonDirectoryAsync<T>(
        string relativeDirectory,
        string searchPattern = "*.json",
        SearchOption searchOption = SearchOption.TopDirectoryOnly,
        JsonSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return StropLoaders.Json.LoadDirectoryAsync<T>(fullDir, searchPattern, searchOption, options, cancellationToken);
    }

    /// <summary>Reads and deserializes a YAML file relative to the content root.</summary>
    public Task<T> ReadYamlAsync<T>(string relativePath, IDeserializer? deserializer = null, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Yaml.LoadAsync<T>(fullPath, deserializer, cancellationToken);
    }

    /// <summary>Reads and deserializes every matching YAML file in a directory.</summary>
    public Task<IReadOnlyList<T>> ReadYamlDirectoryAsync<T>(
        string relativeDirectory,
        string searchPattern = "*.yaml",
        SearchOption searchOption = SearchOption.TopDirectoryOnly,
        IDeserializer? deserializer = null,
        CancellationToken cancellationToken = default)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return StropLoaders.Yaml.LoadDirectoryAsync<T>(fullDir, searchPattern, searchOption, deserializer, cancellationToken);
    }

    /// <summary>Reads a Markdown file with typed YAML front matter relative to the content root.</summary>
    public Task<StropMarkdownDocument<TFrontMatter>> ReadMarkdownAsync<TFrontMatter>(
        string relativePath,
        MarkdownPipeline? pipeline = null,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Markdown.LoadAsync<TFrontMatter>(fullPath, pipeline, ContentRootPath, cancellationToken);
    }

    /// <summary>Reads a Markdown file with untyped front matter relative to the content root.</summary>
    public Task<StropMarkdownDocument> ReadMarkdownAsync(
        string relativePath,
        MarkdownPipeline? pipeline = null,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Markdown.LoadAsync(fullPath, pipeline, ContentRootPath, cancellationToken);
    }

    /// <summary>Reads every matching Markdown file in a directory with typed front matter.</summary>
    public Task<IReadOnlyList<StropMarkdownDocument<TFrontMatter>>> ReadMarkdownDirectoryAsync<TFrontMatter>(
        string relativeDirectory,
        string searchPattern = "*.md",
        SearchOption searchOption = SearchOption.AllDirectories,
        MarkdownPipeline? pipeline = null,
        CancellationToken cancellationToken = default)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return StropLoaders.Markdown.LoadDirectoryAsync<TFrontMatter>(fullDir, searchPattern, searchOption, pipeline, cancellationToken);
    }

    /// <summary>Reads every matching Markdown file in a directory with untyped front matter.</summary>
    public Task<IReadOnlyList<StropMarkdownDocument>> ReadMarkdownDirectoryAsync(
        string relativeDirectory,
        string searchPattern = "*.md",
        SearchOption searchOption = SearchOption.AllDirectories,
        MarkdownPipeline? pipeline = null,
        CancellationToken cancellationToken = default)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return StropLoaders.Markdown.LoadDirectoryAsync(fullDir, searchPattern, searchOption, pipeline, cancellationToken);
    }

    /// <summary>Reads and deserializes an XML file relative to the content root.</summary>
    public Task<T> ReadXmlAsync<T>(string relativePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Xml.LoadAsync<T>(fullPath, cancellationToken);
    }

    /// <summary>Reads an XML file as an <see cref="XDocument"/> relative to the content root.</summary>
    public Task<XDocument> ReadXmlDocumentAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Xml.LoadDocumentAsync(fullPath, cancellationToken);
    }

    /// <summary>Reads elements matching a name from an XML file and projects each to <typeparamref name="T"/>.</summary>
    public Task<IReadOnlyList<T>> ReadXmlElementsAsync<T>(
        string relativePath,
        string elementName,
        Func<XElement, T> mapper,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return StropLoaders.Xml.LoadElementsAsync(fullPath, elementName, mapper, cancellationToken);
    }

    private void TrackDirectory(string directory, string searchPattern, SearchOption searchOption)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(directory, searchPattern, searchOption))
        {
            RegisterInputFile(file);
        }
    }
}
