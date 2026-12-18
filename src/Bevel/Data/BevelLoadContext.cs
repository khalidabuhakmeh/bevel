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
    private readonly HashSet<string> _missingInputs = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>
    ///     Topmost nonexistent ancestor folders of missing files that were read. When one appears, the incremental prebuild reruns.
    /// </summary>
    public IReadOnlyCollection<string> MissingInputs => _missingInputs;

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
    ///     Resolves a path relative to <see cref="ContentRootPath" />. A path starting with <c>@/</c> is relative to
    ///     <see cref="RepoRootPath" /> instead (for example <c>@/samples/App/Program.cs</c>).
    /// </summary>
    public string ResolvePath(string relativeOrAbsolutePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeOrAbsolutePath);
        if (IsRepoPath(relativeOrAbsolutePath)) return ResolveRepoPath(relativeOrAbsolutePath);
        return Path.IsPathRooted(relativeOrAbsolutePath)
            ? Path.GetFullPath(relativeOrAbsolutePath)
            : Path.GetFullPath(Path.Combine(ContentRootPath, relativeOrAbsolutePath));
    }

    /// <summary>
    ///     The dataset being loaded right now, or <c>null</c> outside a dataset load. It is set while items are
    ///     bound, processed and post-processed, so processors can resolve an item's <c>SourcePath</c>. Nested loads
    ///     restore the outer value when they finish.
    /// </summary>
    public BevelDatasetInfo? CurrentDataset { get; private set; }

    internal void SetCurrentDataset(BevelDatasetInfo? dataset)
    {
        CurrentDataset = dataset;
    }

    /// <summary>
    ///     Resolves an item's <c>SourcePath</c> to an absolute path. A path starting with <c>@/</c> is relative to
    ///     <see cref="RepoRootPath" />, an absolute path is returned as is, and any other path is relative to
    ///     <see cref="BevelDatasetInfo.SourceBase" /> of <see cref="CurrentDataset" /> (the dataset directory for
    ///     Markdown directories and file patterns), or to <see cref="ContentRootPath" /> outside a load.
    /// </summary>
    public string ResolveSourcePath(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        if (IsRepoPath(sourcePath) || Path.IsPathRooted(sourcePath)) return ResolvePath(sourcePath);
        return Path.GetFullPath(Path.Combine(CurrentDataset?.SourceBase ?? ContentRootPath, sourcePath));
    }

    /// <summary>
    ///     Records a file as an input of the data build so it is tracked for changes. A missing file is tracked
    ///     through its directory, so creating it reruns the build too. Accepts <c>@/</c> repo paths.
    /// </summary>
    public void RegisterInputFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var full = IsRepoPath(path) ? ResolveRepoPath(path) : Path.GetFullPath(path);
        if (!File.Exists(full) && Path.GetDirectoryName(full) is { Length: > 0 } parent)
        {
            if (Directory.Exists(parent))
            {
                RegisterInputDirectory(parent);
            }
            else
            {
                // Parent folder missing too: track the topmost missing ancestor, so creating it (and the file) reruns the build.
                var missing = parent;
                while (Path.GetDirectoryName(missing) is { Length: > 0 } up && !Directory.Exists(up)) missing = up;
                _missingInputs.Add(missing);
            }
        }

        _inputFiles.Add(full);
        _datasetFiles?.Add(full);
    }

    private string? _repoRoot;

    /// <summary>
    ///     Root of the repository that contains the project: the nearest parent of <see cref="ContentRootPath" /> that
    ///     holds a <c>.git</c> entry, else the nearest one with a <c>.sln</c>/<c>.slnx</c> file, else
    ///     <see cref="ContentRootPath" />. The configuration key <c>Bevel:RepoRoot</c> (relative to the content root)
    ///     overrides the discovery, and the property can be set explicitly.
    /// </summary>
    public string RepoRootPath
    {
        get => _repoRoot ??= DiscoverRepoRoot();
        set
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            _repoRoot = Path.GetFullPath(value, ContentRootPath);
        }
    }

    private string DiscoverRepoRoot()
    {
        if (Configuration["Bevel:RepoRoot"] is { Length: > 0 } configured)
            return Path.GetFullPath(configured, ContentRootPath);
        for (var dir = new DirectoryInfo(ContentRootPath); dir is not null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
                return dir.FullName;
        for (var dir = new DirectoryInfo(ContentRootPath); dir is not null; dir = dir.Parent)
            if (dir.EnumerateFiles("*.slnx").Any() || dir.EnumerateFiles("*.sln").Any())
                return dir.FullName;
        return ContentRootPath;
    }

    private static bool IsRepoPath(string path)
    {
        return path.StartsWith("@/", StringComparison.Ordinal) || path.StartsWith("@\\", StringComparison.Ordinal);
    }

    /// <summary>
    ///     Resolves a path against <see cref="RepoRootPath" />. A leading <c>@/</c> is optional:
    ///     <c>@/samples/App/Program.cs</c> and <c>samples/App/Program.cs</c> are the same file. Absolute paths pass through.
    /// </summary>
    public string ResolveRepoPath(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (IsRepoPath(path)) path = path[2..];
        return Path.IsPathFullyQualified(path)
            ? Path.GetFullPath(path)
            : Path.GetFullPath(Path.Combine(RepoRootPath, path.TrimStart('/', '\\')));
    }

    /// <summary>
    ///     Reads a text file (UTF-8) and registers it as a build input, so an incremental build reruns when it
    ///     changes. <paramref name="path" /> is relative to the content root, or to the repo root with <c>@/</c>.
    ///     A missing file throws <see cref="FileNotFoundException" />; creating it later reruns the build.
    /// </summary>
    public string ReadAllText(string path)
    {
        var full = ResolvePath(path);
        RegisterInputFile(full);
        return File.ReadAllText(full);
    }

    /// <summary>Async form of <see cref="ReadAllText" />.</summary>
    public Task<string> ReadTextAsync(string path, CancellationToken cancellationToken = default)
    {
        var full = ResolvePath(path);
        RegisterInputFile(full);
        return File.ReadAllTextAsync(full, cancellationToken);
    }

    /// <summary>
    ///     Tells whether a file exists and registers it (or, when missing, its directory) as a build input, so
    ///     creating or deleting it reruns the build.
    /// </summary>
    public bool FileExists(string path)
    {
        var full = ResolvePath(path);
        RegisterInputFile(full);
        return File.Exists(full);
    }

    private readonly List<BevelReportedDiagnostic> _reported = [];

    /// <summary>
    ///     Diagnostics reported through <see cref="Report" /> during the build, in the order reported.
    /// </summary>
    public IReadOnlyList<BevelReportedDiagnostic> ReportedDiagnostics => _reported;

    /// <summary>
    ///     Reports a diagnostic from a processor or loader. Prebuild prints it as
    ///     <c>file(line,column): warning CODE: message</c>; warnings show up in <c>dotnet build</c>, and any error
    ///     fails the build after all datasets have loaded, so one run lists every problem.
    /// </summary>
    /// <param name="severity">Warning or error.</param>
    /// <param name="code">Your own code, for example <c>DOC001</c>. Letters, digits, <c>_</c> and <c>-</c> only.</param>
    /// <param name="message">One-line message; line breaks are replaced by spaces.</param>
    /// <param name="file">Source file the problem is in (relative paths resolve against the content root; <c>@/</c> works). Optional.</param>
    /// <param name="line">1-based line in <paramref name="file" />; 0 when unknown.</param>
    /// <param name="column">1-based column; 0 means 1 when a line is given.</param>
    public void Report(BevelSeverity severity, string code, string message, string? file = null, int line = 0,
        int column = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!code.All(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException($"Diagnostic code '{code}' may contain only letters, digits, '_' and '-'.",
                nameof(code));
        var text = string.Join(' ',
            message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        var full = string.IsNullOrWhiteSpace(file) ? null : ResolvePath(file);
        if (full is not null && line > 0 && column <= 0) column = 1;
        _reported.Add(new BevelReportedDiagnostic(severity, code, text, full, Math.Max(line, 0), Math.Max(column, 0)));
    }

    /// <summary>Reports a warning. See <see cref="Report" />.</summary>
    public void ReportWarning(string code, string message, string? file = null, int line = 0, int column = 0)
    {
        Report(BevelSeverity.Warning, code, message, file, line, column);
    }

    /// <summary>Reports an error that fails the build. See <see cref="Report" />.</summary>
    public void ReportError(string code, string message, string? file = null, int line = 0, int column = 0)
    {
        Report(BevelSeverity.Error, code, message, file, line, column);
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

    /// <summary>True when prebuild is running for the <c>Development</c> environment.</summary>
    internal bool IsDevelopment => string.Equals(EnvironmentName, "Development", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    ///     Returns a forward-slash path relative to <see cref="ContentRootPath" />, or <see langword="null" /> if
    ///     <paramref name="fullPath" /> lies outside <see cref="ContentRootPath" />.
    /// </summary>
    internal string? ToRelativeContentPath(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath)) return null;
        var resolved = Path.GetFullPath(fullPath);
        var root = Path.TrimEndingDirectorySeparator(ContentRootPath);
        var rootPrefix = root + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(rootPrefix, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal))
            return null;
        return resolved[rootPrefix.Length..].Replace('\\', '/');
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
        return EndDatasetWithFiles().Count;
    }

    /// <summary>Project-relative files registered since <see cref="BeginDataset" />.</summary>
    internal IReadOnlyList<string> EndDatasetWithFiles()
    {
        var files = _datasetFiles is null
            ? Array.Empty<string>()
            : _datasetFiles
                .Select(ToRelativeContentPath)
                .Where(static p => p is { Length: > 0 })
                .Select(static p => p!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        _datasetFiles = null;
        return files;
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
    internal List<BevelDatasetProvenance> DatasetProvenance { get; } = [];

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

/// <summary>Severity of a <see cref="BevelReportedDiagnostic" />.</summary>
public enum BevelSeverity
{
    /// <summary>Shown in the build output; the build continues.</summary>
    Warning,

    /// <summary>Shown in the build output; the build fails.</summary>
    Error
}

/// <summary>A diagnostic reported through <see cref="BevelLoadContext.Report" />.</summary>
/// <param name="Severity">Warning or error.</param>
/// <param name="Code">The reporter's own code (for example <c>DOC001</c>).</param>
/// <param name="Message">Single-line message.</param>
/// <param name="File">Absolute path of the file the problem is in, or null.</param>
/// <param name="Line">1-based line, or 0.</param>
/// <param name="Column">1-based column, or 0.</param>
public sealed record BevelReportedDiagnostic(
    BevelSeverity Severity,
    string Code,
    string Message,
    string? File,
    int Line,
    int Column);
