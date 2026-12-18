using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using System.Xml.Serialization;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Bevel;

/// <summary>
///     A Markdown document with typed YAML front matter. <see cref="RawMarkdown" /> is the body with the front
///     matter removed. Bevel does not render Markdown; render it in a component.
/// </summary>
/// <typeparam name="TFrontMatter">Frontmatter model type.</typeparam>
public sealed record BevelMarkdownDocument<TFrontMatter>(
    string Slug,
    string SourcePath,
    TFrontMatter FrontMatter,
    string RawMarkdown);

/// <summary>
///     A Markdown document with dynamic string-keyed front matter. <see cref="RawMarkdown" /> is the body with the
///     front matter removed. Bevel does not render Markdown; render it in a component.
/// </summary>
public sealed record BevelMarkdownDocument(
    string Slug,
    string SourcePath,
    IReadOnlyDictionary<string, string> FrontMatter,
    string RawMarkdown);

/// <summary>
///     Built-in static data retrieval helpers for JSON, YAML, Markdown (with YAML frontmatter), and XML.
/// </summary>
public static class BevelLoaders
{
    /// <summary>Loader for JSON files.</summary>
    public static JsonDataLoader Json { get; } = new();

    /// <summary>Loader for YAML files.</summary>
    public static YamlDataLoader Yaml { get; } = new();

    /// <summary>Loader for Markdown files.</summary>
    public static MarkdownDataLoader Markdown { get; } = new();

    /// <summary>Loader for XML files.</summary>
    public static XmlDataLoader Xml { get; } = new();

    /// <summary>Loads JSON files.</summary>
    public sealed class JsonDataLoader
    {
        private static readonly JsonSerializerOptions DefaultOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Converters = { new JsonStringEnumConverter() }
        };

        /// <summary>Loads and deserializes a single JSON file.</summary>
        public async Task<T> LoadAsync<T>(string filePath, JsonSerializerOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            await using var stream = File.OpenRead(filePath);
            var result = await JsonSerializer.DeserializeAsync<T>(stream, options ?? DefaultOptions, cancellationToken);
            return result ??
                   throw new InvalidOperationException(
                       $"JSON file '{filePath}' deserialized to null for type {typeof(T).Name}.");
        }

        /// <summary>Loads and deserializes all matching JSON files in a directory.</summary>
        public async Task<IReadOnlyList<T>> LoadDirectoryAsync<T>(
            string directoryPath,
            string searchPattern = "*.json",
            SearchOption searchOption = SearchOption.TopDirectoryOnly,
            JsonSerializerOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
            if (!Directory.Exists(directoryPath)) return [];

            var files = Directory.GetFiles(directoryPath, searchPattern, searchOption)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var items = new List<T>();
            foreach (var file in files) items.Add(await LoadAsync<T>(file, options, cancellationToken));
            return items;
        }
    }

    /// <summary>Loads YAML files.</summary>
    public sealed class YamlDataLoader
    {
        private static readonly IDeserializer DefaultDeserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithTypeConverter(new DateOnlyYamlConverter())
            .WithTypeConverter(new TimeOnlyYamlConverter())
            .WithNodeDeserializer(new PositionalRecordNodeDeserializer())
            .IgnoreUnmatchedProperties()
            .Build();

        /// <summary>Loads and deserializes a single YAML file.</summary>
        public async Task<T> LoadAsync<T>(string filePath, IDeserializer? deserializer = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var text = await File.ReadAllTextAsync(filePath, cancellationToken);
            var result = (deserializer ?? DefaultDeserializer).Deserialize<T>(text);
            return result ??
                   throw new InvalidOperationException(
                       $"YAML file '{filePath}' deserialized to null for type {typeof(T).Name}.");
        }

        /// <summary>Loads and deserializes all matching YAML files in a directory.</summary>
        public async Task<IReadOnlyList<T>> LoadDirectoryAsync<T>(
            string directoryPath,
            string searchPattern = "*.yaml",
            SearchOption searchOption = SearchOption.TopDirectoryOnly,
            IDeserializer? deserializer = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
            if (!Directory.Exists(directoryPath)) return [];

            var patterns = searchPattern == "*.yaml" ? new[] { "*.yaml", "*.yml" } : new[] { searchPattern };
            var files = patterns
                .SelectMany(pattern => Directory.GetFiles(directoryPath, pattern, searchOption))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var items = new List<T>();
            foreach (var file in files) items.Add(await LoadAsync<T>(file, deserializer, cancellationToken));
            return items;
        }

        internal static T DeserializeFrontMatter<T>(string yamlText)
        {
            if (string.IsNullOrWhiteSpace(yamlText)) return Activator.CreateInstance<T>();
            return DefaultDeserializer.Deserialize<T>(yamlText);
        }

        internal static IDictionary<string, string> DeserializeFrontMatterDictionary(string yamlText)
        {
            if (string.IsNullOrWhiteSpace(yamlText))
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var raw = DefaultDeserializer.Deserialize<Dictionary<string, object?>>(yamlText)
                      ?? new Dictionary<string, object?>();
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in raw) result[k] = v?.ToString() ?? string.Empty;
            return result;
        }
    }

    /// <summary>Loads Markdown files with front matter.</summary>
    public sealed class MarkdownDataLoader
    {
        /// <summary>Loads a Markdown file with typed front matter.</summary>
        public async Task<BevelMarkdownDocument<TFrontMatter>> LoadAsync<TFrontMatter>(
            string filePath,
            string? rootDirectory = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
            var (yaml, body) = SplitFrontMatter(raw);
            var frontMatter = YamlDataLoader.DeserializeFrontMatter<TFrontMatter>(yaml);
            return new BevelMarkdownDocument<TFrontMatter>(
                Slugify(filePath), RelativeTo(filePath, rootDirectory), frontMatter, body);
        }

        /// <summary>Loads a Markdown file with untyped front matter.</summary>
        public async Task<BevelMarkdownDocument> LoadAsync(
            string filePath,
            string? rootDirectory = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
            var (yaml, body) = SplitFrontMatter(raw);
            var frontMatter = YamlDataLoader.DeserializeFrontMatterDictionary(yaml);
            return new BevelMarkdownDocument(
                Slugify(filePath),
                RelativeTo(filePath, rootDirectory),
                new Dictionary<string, string>(frontMatter, StringComparer.OrdinalIgnoreCase),
                body);
        }

        // File-name slugs are NFC-normalized (not lowercased) so macOS (NFD) and Linux/Windows (NFC) agree.
        internal static string Slugify(string filePath)
        {
            return Path.GetFileNameWithoutExtension(filePath).Normalize(System.Text.NormalizationForm.FormC);
        }

        private static string RelativeTo(string filePath, string? rootDirectory)
        {
            return rootDirectory is not null
                ? Path.GetRelativePath(rootDirectory, filePath).Replace('\\', '/')
                : Path.GetFileName(filePath);
        }

        /// <summary>Loads all matching Markdown files in a directory with typed front matter.</summary>
        public async Task<IReadOnlyList<BevelMarkdownDocument<TFrontMatter>>> LoadDirectoryAsync<TFrontMatter>(
            string directoryPath,
            string searchPattern = "*.md",
            SearchOption searchOption = SearchOption.AllDirectories,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
            if (!Directory.Exists(directoryPath)) return [];

            var files = Directory.GetFiles(directoryPath, searchPattern, searchOption)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var docs = new List<BevelMarkdownDocument<TFrontMatter>>();
            foreach (var file in files)
                docs.Add(await LoadAsync<TFrontMatter>(file, directoryPath, cancellationToken));
            return docs;
        }

        /// <summary>Loads all matching Markdown files in a directory with untyped front matter.</summary>
        public async Task<IReadOnlyList<BevelMarkdownDocument>> LoadDirectoryAsync(
            string directoryPath,
            string searchPattern = "*.md",
            SearchOption searchOption = SearchOption.AllDirectories,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
            if (!Directory.Exists(directoryPath)) return [];

            var files = Directory.GetFiles(directoryPath, searchPattern, searchOption)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var docs = new List<BevelMarkdownDocument>();
            foreach (var file in files) docs.Add(await LoadAsync(file, directoryPath, cancellationToken));
            return docs;
        }

        /// <summary>One Markdown file, read, split and parsed once for the dataset loader.</summary>
        internal readonly record struct ParsedDocument(string Slug, string SourcePath, JsonObject Front, string Body);

        /// <summary>
        ///     Reads a Markdown file once: one read, one front matter split, one YAML parse. The front matter is the root
        ///     mapping as a node (empty when there is none).
        /// </summary>
        internal static async Task<ParsedDocument> ReadParsedAsync(string filePath, string? rootDirectory,
            CancellationToken cancellationToken)
        {
            var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
            var (yaml, body) = SplitFrontMatter(raw);
            return new ParsedDocument(Slugify(filePath), RelativeTo(filePath, rootDirectory), ParseFrontMatter(yaml),
                body);
        }

        /// <summary>The files <see cref="LoadDirectoryAsync(string,string,SearchOption,CancellationToken)" /> would read, in its order.</summary>
        internal static IEnumerable<string> ListFiles(string directoryPath, string searchPattern,
            SearchOption searchOption)
        {
            return Directory.Exists(directoryPath)
                ? Directory.GetFiles(directoryPath, searchPattern, searchOption)
                    .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase)
                : [];
        }

        // The Markdown dataset path used to parse twice: a strict Dictionary<string, object?> parse (whose result was
        // discarded) and then a lenient untyped one. Its effective behavior is kept with a single parse: a root that is
        // not a mapping (or a mapping with a non-scalar key) raises exactly what the strict parse raised.
        internal static JsonObject ParseFrontMatter(string yaml)
        {
            if (string.IsNullOrWhiteSpace(yaml)) return new JsonObject();
            object? raw;
            try
            {
                raw = BevelYamlNodes.Untyped.Deserialize<object?>(yaml);
            }
            catch
            {
                YamlDataLoader.DeserializeFrontMatterDictionary(yaml); // its error wins, as it always did
                throw;
            }

            if (raw is null) return new JsonObject();
            if (raw is not IDictionary map || map.Keys.Cast<object?>().Any(static k => k is IDictionary or IList))
            {
                YamlDataLoader.DeserializeFrontMatterDictionary(yaml); // throws
                return new JsonObject();
            }

            return BevelYamlNodes.ToNode(raw) as JsonObject ?? new JsonObject();
        }

        private static bool IsDelimiter(ReadOnlySpan<char> line)
        {
            return line.Length >= 3 && line.StartsWith("---", StringComparison.Ordinal) &&
                   line[3..].IndexOfAnyExcept(" \t") < 0;
        }

        // Always returns LF-normalized text. A delimiter is "---" plus optional spaces/tabs on a line of its own.
        // Works on spans: without a '\r' the only allocations are the front matter and the body.
        private static (string Yaml, string Body) SplitFrontMatter(string raw)
        {
            var text = raw.Contains('\r') ? raw.Replace("\r\n", "\n").Replace('\r', '\n') : raw;
            var span = text.AsSpan();
            var firstEnd = span.IndexOf('\n');
            if (!IsDelimiter(firstEnd < 0 ? span : span[..firstEnd]) || firstEnd < 0) return (string.Empty, text);

            var yamlStart = firstEnd + 1;
            var pos = yamlStart;
            while (true)
            {
                var rest = span[pos..];
                var nl = rest.IndexOf('\n');
                if (IsDelimiter(nl < 0 ? rest : rest[..nl]))
                {
                    var yaml = pos == yamlStart ? string.Empty : text.Substring(yamlStart, pos - 1 - yamlStart);
                    var afterClose = nl < 0 ? ReadOnlySpan<char>.Empty : span[(pos + nl + 1)..];
                    var body = afterClose.TrimStart('\n');
                    return (yaml, body.Length == 0 ? string.Empty : body.ToString());
                }

                if (nl < 0) return (string.Empty, text);
                pos += nl + 1;
            }
        }
    }

    /// <summary>Loads XML files.</summary>
    public sealed class XmlDataLoader
    {
        /// <summary>Loads and deserializes a single XML file.</summary>
        public async Task<T> LoadAsync<T>(string filePath, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var xml = await File.ReadAllTextAsync(filePath, cancellationToken);
            var serializer = new XmlSerializer(typeof(T));
            using var reader = new StringReader(xml);
            var result = serializer.Deserialize(reader);
            return result is T typed
                ? typed
                : throw new InvalidOperationException(
                    $"XML file '{filePath}' failed to deserialize into {typeof(T).Name}.");
        }

        /// <summary>Loads an XML file as an <see cref="XDocument" />.</summary>
        public async Task<XDocument> LoadDocumentAsync(string filePath, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            await using var stream = File.OpenRead(filePath);
            return await XDocument.LoadAsync(stream, LoadOptions.SetLineInfo, cancellationToken);
        }

        /// <summary>Loads elements from an XML file and projects each to <typeparamref name="T" />.</summary>
        public async Task<IReadOnlyList<T>> LoadElementsAsync<T>(
            string filePath,
            string elementName,
            Func<XElement, T> mapper,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(mapper);
            var doc = await LoadDocumentAsync(filePath, cancellationToken);
            return doc.Descendants(elementName).Select(mapper).ToList();
        }
    }

    private sealed class PositionalRecordNodeDeserializer : INodeDeserializer
    {
        public bool Deserialize(
            IParser parser,
            Type expectedType,
            Func<IParser, Type, object?> nestedObjectDeserializer,
            out object? value,
            ObjectDeserializer rootDeserializer)
        {
            if (expectedType.IsInterface ||
                expectedType.IsAbstract ||
                expectedType.IsPrimitive ||
                expectedType == typeof(string) ||
                typeof(IEnumerable).IsAssignableFrom(expectedType) ||
                expectedType.GetConstructor(Type.EmptyTypes) is not null)
            {
                value = null;
                return false;
            }

            var ctors = expectedType.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
            if (ctors.Length == 0)
            {
                value = null;
                return false;
            }

            var ctor = ctors.OrderByDescending(static c => c.GetParameters().Length).First();
            var parameters = ctor.GetParameters();
            if (parameters.Length == 0)
            {
                value = null;
                return false;
            }

            if (!parser.TryConsume<MappingStart>(out _))
            {
                value = null;
                return false;
            }

            var args = new object?[parameters.Length];
            var assigned = new bool[parameters.Length];
            var paramLookup = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < parameters.Length; i++)
                if (parameters[i].Name is { } pName)
                    paramLookup[pName] = i;

            var extraProps = new List<(PropertyInfo Prop, object? Val)>();

            while (!parser.TryConsume<MappingEnd>(out _))
            {
                var keyScalar = parser.Consume<Scalar>();
                var key = keyScalar.Value;

                if (paramLookup.TryGetValue(key, out var idx))
                {
                    args[idx] = nestedObjectDeserializer(parser, parameters[idx].ParameterType);
                    assigned[idx] = true;
                }
                else
                {
                    var prop = expectedType.GetProperty(
                        key,
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                    if (prop is not null && prop.CanWrite)
                    {
                        var propVal = nestedObjectDeserializer(parser, prop.PropertyType);
                        extraProps.Add((prop, propVal));
                    }
                    else
                    {
                        // Skip unmatched YAML value
                        _ = nestedObjectDeserializer(parser, typeof(object));
                    }
                }
            }

            for (var i = 0; i < parameters.Length; i++)
                if (!assigned[i])
                {
                    if (parameters[i].HasDefaultValue)
                    {
                        args[i] = parameters[i].DefaultValue;
                    }
                    else
                    {
                        var pType = parameters[i].ParameterType;
                        args[i] = pType.IsValueType ? Activator.CreateInstance(pType) : null;
                    }
                }

            var instance = ctor.Invoke(args);
            foreach (var (prop, val) in extraProps) prop.SetValue(instance, val);

            value = instance;
            return true;
        }
    }

    private sealed class DateOnlyYamlConverter : IYamlTypeConverter
    {
        public bool Accepts(Type type)
        {
            return type == typeof(DateOnly) || type == typeof(DateOnly?);
        }

        public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
        {
            var scalar = parser.Consume<Scalar>();
            if (string.IsNullOrWhiteSpace(scalar.Value)) return type == typeof(DateOnly?) ? null : default(DateOnly);
            return DateOnly.Parse(scalar.Value, CultureInfo.InvariantCulture);
        }

        public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
        {
            if (value is DateOnly date)
                emitter.Emit(new Scalar(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        }
    }

    private sealed class TimeOnlyYamlConverter : IYamlTypeConverter
    {
        public bool Accepts(Type type)
        {
            return type == typeof(TimeOnly) || type == typeof(TimeOnly?);
        }

        public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
        {
            var scalar = parser.Consume<Scalar>();
            if (string.IsNullOrWhiteSpace(scalar.Value)) return type == typeof(TimeOnly?) ? null : default(TimeOnly);
            return TimeOnly.Parse(scalar.Value, CultureInfo.InvariantCulture);
        }

        public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
        {
            if (value is TimeOnly time)
                emitter.Emit(new Scalar(time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)));
        }
    }
}
