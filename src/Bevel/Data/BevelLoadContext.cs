using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Configuration;
using YamlDotNet.Serialization;

namespace Bevel;

/// <summary>
///     Execution context passed to <see cref="IBevelDataLoader" /> instances during the prebuild stage.
///     Provides path resolution, built-in JSON/YAML/Markdown/XML loaders, and access to previously loaded datasets.
/// </summary>
public sealed class BevelLoadContext
{
    private static readonly IServiceProvider EmptyServices = new EmptyServiceProvider();
    private readonly Dictionary<string, object?> _datasets = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _diagnostics = [];
    private readonly HashSet<string> _inputFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _inputDirectories = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _recursiveInputDirectories = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Creates a context rooted at <paramref name="contentRootPath" />.</summary>
    public BevelLoadContext(string contentRootPath)
        : this(contentRootPath, null, null, null)
    {
    }

    /// <summary>Creates a context with configuration, environment name and services.</summary>
    public BevelLoadContext(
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
    ///     Build-time configuration (appsettings.json, appsettings.{Environment}.json, user secrets, environment variables).
    /// </summary>
    public IConfiguration Configuration { get; }

    /// <summary>
    ///     Environment the prebuild runs in (e.g. <c>Development</c>, <c>Production</c>).
    /// </summary>
    public string EnvironmentName { get; }

    /// <summary>
    ///     Service provider scoped to the loader currently executing (empty when no startup is configured).
    /// </summary>
    public IServiceProvider Services { get; internal set; }

    /// <summary>
    ///     Root directory of the ASP.NET Core project being built.
    /// </summary>
    public string ContentRootPath { get; }

    /// <summary>
    ///     Files read through context helpers (or registered manually) for incremental prebuild tracking.
    /// </summary>
    public IReadOnlyCollection<string> InputFiles => _inputFiles;

    /// <summary>
    ///     Directories whose listing was read (wildcard roots, directory loads). A file added to or removed from one
    ///     invalidates the incremental prebuild.
    /// </summary>
    public IReadOnlyCollection<string> InputDirectories => _inputDirectories;

    /// <summary>
    ///     Directories read recursively (<c>**</c> wildcard roots, <see cref="SearchOption.AllDirectories" /> loads). A file added or removed
    ///     anywhere beneath one, including in a new nested folder, invalidates the incremental prebuild.
    /// </summary>
    public IReadOnlyCollection<string> RecursiveInputDirectories => _recursiveInputDirectories;

    /// <summary>Records a directory read recursively, so additions and deletions anywhere beneath it are tracked.</summary>
    public void RegisterRecursiveInputDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        RegisterInputDirectory(path);
        _recursiveInputDirectories.Add(Path.GetFullPath(path));
    }

    /// <summary>Records a directory whose listing was read, so additions and deletions are tracked.</summary>
    public void RegisterInputDirectory(string path)
    {
        if (!string.IsNullOrWhiteSpace(path)) _inputDirectories.Add(Path.GetFullPath(path));
    }

    /// <summary>
    ///     Informational messages recorded by loaders during prebuild.
    /// </summary>
    public IReadOnlyList<string> Diagnostics => _diagnostics;

    /// <summary>
    ///     Resolves a path relative to <see cref="ContentRootPath" />.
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
        if (string.IsNullOrWhiteSpace(path)) return;
        var full = Path.GetFullPath(path);
        _inputFiles.Add(full);
        _datasetFiles?.Add(full);
    }

    private HashSet<string>? _datasetFiles;
    private long _processorTicks;

    /// <summary>Adds time spent inside processors for the dataset being loaded (build stats).</summary>
    internal void AddProcessorTicks(long startTimestamp)
    {
        _processorTicks += System.Diagnostics.Stopwatch.GetTimestamp() - startTimestamp;
    }

    /// <summary>Splits the dataset's total time into load time and processor time.</summary>
    internal (TimeSpan Load, TimeSpan Processor) SplitTime(TimeSpan total)
    {
        var processor = System.Diagnostics.Stopwatch.GetElapsedTime(0, _processorTicks);
        if (processor > total) processor = total;
        return (total - processor, processor);
    }

    /// <summary>Starts counting the files registered for the dataset being loaded (for build stats).</summary>
    internal void BeginDataset()
    {
        _processorTicks = 0;
        _datasetFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Number of files registered since <see cref="BeginDataset" />.</summary>
    internal int EndDataset()
    {
        var n = _datasetFiles?.Count ?? 0;
        _datasetFiles = null;
        return n;
    }

    /// <summary>Items removed by processors, per processor name.</summary>
    internal Dictionary<string, int> RemovedCounts(string dataset)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (_removed.TryGetValue(dataset, out var list))
            foreach (var (_, processor) in list.OrderBy(static r => r.Processor, StringComparer.Ordinal))
                result[processor] = result.GetValueOrDefault(processor) + 1;
        return result;
    }

    internal List<BevelDatasetStats> DatasetStats { get; } = [];
    internal List<BevelWarningStats> WarningStats { get; } = [];

    /// <summary>Writes a diagnostic message to the data build log.</summary>
    public void Log(string message)
    {
        if (!string.IsNullOrWhiteSpace(message)) _diagnostics.Add(message);
    }

    /// <summary>
    ///     Retrieves a dataset produced by an earlier loader (combine with <see cref="DependsOnAttribute" />).
    /// </summary>
    public T Get<T>(string datasetName)
    {
        if (!_datasets.TryGetValue(datasetName, out var value))
            throw new KeyNotFoundException(
                $"Dataset '{datasetName}' has not been loaded yet. Ensure this loader declares [DependsOn(\"{datasetName}\")].");

        if (value is T typed) return typed;

        throw new InvalidCastException(
            $"Dataset '{datasetName}' is of type '{value?.GetType().FullName ?? "null"}', not '{typeof(T).FullName}'.");
    }

    /// <summary>Gets an already loaded dataset by name; returns <see langword="false" /> if it is not available.</summary>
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

    private readonly Dictionary<string, List<(object Item, string Processor)>> _removed =
        new(StringComparer.OrdinalIgnoreCase);

    internal void RecordRemoved(string dataset, object item, string processor)
    {
        if (!_removed.TryGetValue(dataset, out var list)) _removed[dataset] = list = [];
        list.Add((item, processor));
    }

    /// <summary>The processor that removed the item of <paramref name="dataset" /> whose <paramref name="keyMember" /> equals <paramref name="key" />.</summary>
    internal string? RemovedBy(string dataset, string keyMember, string key)
    {
        if (!_removed.TryGetValue(dataset, out var list)) return null;
        foreach (var (item, processor) in list)
        {
            var t = item.GetType();
            const BindingFlags f = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
            var v = t.GetProperty(keyMember, f)?.GetValue(item) ?? t.GetField(keyMember, f)?.GetValue(item);
            if (BevelReferences.KeyText(v) is { } text && string.Equals(text, key, StringComparison.OrdinalIgnoreCase))
                return processor;
        }

        return null;
    }

    internal void Set(string datasetName, object? value)
    {
        _datasets[datasetName] = value;
    }

    /// <summary>Reads and deserializes a JSON file relative to the content root.</summary>
    public Task<T> ReadJsonAsync<T>(string relativePath, JsonSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Json.LoadAsync<T>(fullPath, options, cancellationToken);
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
        return BevelLoaders.Json.LoadDirectoryAsync<T>(fullDir, searchPattern, searchOption, options,
            cancellationToken);
    }

    /// <summary>Reads and deserializes a YAML file relative to the content root.</summary>
    public Task<T> ReadYamlAsync<T>(string relativePath, IDeserializer? deserializer = null,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Yaml.LoadAsync<T>(fullPath, deserializer, cancellationToken);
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
        return BevelLoaders.Yaml.LoadDirectoryAsync<T>(fullDir, searchPattern, searchOption, deserializer,
            cancellationToken);
    }

    /// <summary>Reads a Markdown file with typed YAML front matter relative to the content root.</summary>
    public Task<BevelMarkdownDocument<TFrontMatter>> ReadMarkdownAsync<TFrontMatter>(
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Markdown.LoadAsync<TFrontMatter>(fullPath, ContentRootPath, cancellationToken);
    }

    /// <summary>Reads a Markdown file with untyped front matter relative to the content root.</summary>
    public Task<BevelMarkdownDocument> ReadMarkdownAsync(
        string relativePath,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Markdown.LoadAsync(fullPath, ContentRootPath, cancellationToken);
    }

    /// <summary>Reads every matching Markdown file in a directory with typed front matter.</summary>
    public Task<IReadOnlyList<BevelMarkdownDocument<TFrontMatter>>> ReadMarkdownDirectoryAsync<TFrontMatter>(
        string relativeDirectory,
        string searchPattern = "*.md",
        SearchOption searchOption = SearchOption.AllDirectories,
        CancellationToken cancellationToken = default)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return BevelLoaders.Markdown.LoadDirectoryAsync<TFrontMatter>(fullDir, searchPattern, searchOption,
            cancellationToken);
    }

    /// <summary>Reads every matching Markdown file in a directory with untyped front matter.</summary>
    public Task<IReadOnlyList<BevelMarkdownDocument>> ReadMarkdownDirectoryAsync(
        string relativeDirectory,
        string searchPattern = "*.md",
        SearchOption searchOption = SearchOption.AllDirectories,
        CancellationToken cancellationToken = default)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return BevelLoaders.Markdown.LoadDirectoryAsync(fullDir, searchPattern, searchOption,
            cancellationToken);
    }

    /// <summary>Reads and deserializes an XML file relative to the content root.</summary>
    public Task<T> ReadXmlAsync<T>(string relativePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Xml.LoadAsync<T>(fullPath, cancellationToken);
    }

    /// <summary>Reads an XML file as an <see cref="XDocument" /> relative to the content root.</summary>
    public Task<XDocument> ReadXmlDocumentAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Xml.LoadDocumentAsync(fullPath, cancellationToken);
    }

    /// <summary>Reads elements matching a name from an XML file and projects each to <typeparamref name="T" />.</summary>
    public Task<IReadOnlyList<T>> ReadXmlElementsAsync<T>(
        string relativePath,
        string elementName,
        Func<XElement, T> mapper,
        CancellationToken cancellationToken = default)
    {
        var fullPath = ResolvePath(relativePath);
        RegisterInputFile(fullPath);
        return BevelLoaders.Xml.LoadElementsAsync(fullPath, elementName, mapper, cancellationToken);
    }

    /// <summary>Tracks a Markdown directory as an input and lists its files in the order the loaders read them.</summary>
    internal IEnumerable<string> ListMarkdownFiles(string relativeDirectory, string searchPattern,
        SearchOption searchOption)
    {
        var fullDir = ResolvePath(relativeDirectory);
        TrackDirectory(fullDir, searchPattern, searchOption);
        return BevelLoaders.MarkdownDataLoader.ListFiles(fullDir, searchPattern, searchOption);
    }

    private void TrackDirectory(string directory, string searchPattern, SearchOption searchOption)
    {
        if (!Directory.Exists(directory)) return;

        RegisterInputDirectory(directory);
        if (searchOption == SearchOption.AllDirectories) _recursiveInputDirectories.Add(Path.GetFullPath(directory));
        foreach (var file in Directory.GetFiles(directory, searchPattern, searchOption)) RegisterInputFile(file);
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType)
        {
            return null;
        }
    }
}
