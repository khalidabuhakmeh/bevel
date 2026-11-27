using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using System.Xml.Serialization;
using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Strop;

/// <summary>
/// Represents a heading extracted from a Markdown document for table-of-contents generation.
/// </summary>
public sealed record MarkdownHeading(int Level, string Text, string Id);

/// <summary>
/// Represents a parsed Markdown document with typed YAML frontmatter and rendered HTML.
/// </summary>
/// <typeparam name="TFrontMatter">Frontmatter model type.</typeparam>
public sealed record StropMarkdownDocument<TFrontMatter>(
    string Slug,
    string SourcePath,
    TFrontMatter FrontMatter,
    string RawMarkdown,
    string Html,
    string Excerpt,
    int WordCount,
    int ReadingMinutes,
    IReadOnlyList<MarkdownHeading> Headings);

/// <summary>
/// Represents a parsed Markdown document with dynamic string-keyed frontmatter.
/// </summary>
public sealed record StropMarkdownDocument(
    string Slug,
    string SourcePath,
    IReadOnlyDictionary<string, string> FrontMatter,
    string RawMarkdown,
    string Html,
    string Excerpt,
    int WordCount,
    int ReadingMinutes,
    IReadOnlyList<MarkdownHeading> Headings);

/// <summary>
/// Built-in static data retrieval helpers for JSON, YAML, Markdown (with YAML frontmatter), and XML.
/// </summary>
public static class StropLoaders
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
        public async Task<T> LoadAsync<T>(string filePath, JsonSerializerOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            await using var stream = File.OpenRead(filePath);
            var result = await JsonSerializer.DeserializeAsync<T>(stream, options ?? DefaultOptions, cancellationToken);
            return result ?? throw new InvalidOperationException($"JSON file '{filePath}' deserialized to null for type {typeof(T).Name}.");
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
            if (!Directory.Exists(directoryPath))
            {
                return [];
            }

            var files = Directory.GetFiles(directoryPath, searchPattern, searchOption)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var items = new List<T>();
            foreach (var file in files)
            {
                items.Add(await LoadAsync<T>(file, options, cancellationToken));
            }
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
        public async Task<T> LoadAsync<T>(string filePath, IDeserializer? deserializer = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var text = await File.ReadAllTextAsync(filePath, cancellationToken);
            var result = (deserializer ?? DefaultDeserializer).Deserialize<T>(text);
            return result ?? throw new InvalidOperationException($"YAML file '{filePath}' deserialized to null for type {typeof(T).Name}.");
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
            if (!Directory.Exists(directoryPath))
            {
                return [];
            }

            var patterns = searchPattern == "*.yaml" ? new[] { "*.yaml", "*.yml" } : new[] { searchPattern };
            var files = patterns
                .SelectMany(pattern => Directory.GetFiles(directoryPath, pattern, searchOption))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var items = new List<T>();
            foreach (var file in files)
            {
                items.Add(await LoadAsync<T>(file, deserializer, cancellationToken));
            }
            return items;
        }

        internal static T DeserializeFrontMatter<T>(string yamlText)
        {
            if (string.IsNullOrWhiteSpace(yamlText))
            {
                return Activator.CreateInstance<T>();
            }
            return DefaultDeserializer.Deserialize<T>(yamlText);
        }

        internal static IDictionary<string, string> DeserializeFrontMatterDictionary(string yamlText)
        {
            if (string.IsNullOrWhiteSpace(yamlText))
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            var raw = DefaultDeserializer.Deserialize<Dictionary<string, object?>>(yamlText)
                ?? new Dictionary<string, object?>();
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in raw)
            {
                result[k] = v?.ToString() ?? string.Empty;
            }
            return result;
        }
    }

    /// <summary>Loads Markdown files with front matter.</summary>
    public sealed class MarkdownDataLoader
    {
        private static readonly MarkdownPipeline DefaultPipeline = new MarkdownPipelineBuilder()
            .UseAdvancedExtensions()
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
            .Build();

        /// <summary>Loads a Markdown file with typed front matter.</summary>
        public async Task<StropMarkdownDocument<TFrontMatter>> LoadAsync<TFrontMatter>(
            string filePath,
            MarkdownPipeline? pipeline = null,
            string? rootDirectory = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
            var (yaml, body) = SplitFrontMatter(raw);

            var frontMatter = YamlDataLoader.DeserializeFrontMatter<TFrontMatter>(yaml);
            var activePipeline = pipeline ?? DefaultPipeline;
            var syntaxTree = Markdig.Markdown.Parse(body, activePipeline);
            var html = syntaxTree.ToHtml(activePipeline);
            var headings = ExtractHeadings(syntaxTree);
            var bodyParagraphText = ExtractParagraphText(syntaxTree);
            var fullText = ExtractWordCountText(syntaxTree);
            var wordCount = CountWords(fullText);
            var readingMinutes = Math.Max(1, (int)Math.Ceiling(wordCount / 220.0));
            var excerpt = BuildExcerpt(bodyParagraphText, 220);
            var slug = Path.GetFileNameWithoutExtension(filePath);
            var relativePath = rootDirectory is not null
                ? Path.GetRelativePath(rootDirectory, filePath).Replace('\\', '/')
                : Path.GetFileName(filePath);

            return new StropMarkdownDocument<TFrontMatter>(
                Slug: slug,
                SourcePath: relativePath,
                FrontMatter: frontMatter,
                RawMarkdown: body,
                Html: html,
                Excerpt: excerpt,
                WordCount: wordCount,
                ReadingMinutes: readingMinutes,
                Headings: headings);
        }

        /// <summary>Loads a Markdown file with untyped front matter.</summary>
        public async Task<StropMarkdownDocument> LoadAsync(
            string filePath,
            MarkdownPipeline? pipeline = null,
            string? rootDirectory = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            var raw = await File.ReadAllTextAsync(filePath, cancellationToken);
            var (yaml, body) = SplitFrontMatter(raw);

            var frontMatter = YamlDataLoader.DeserializeFrontMatterDictionary(yaml);
            var activePipeline = pipeline ?? DefaultPipeline;
            var syntaxTree = Markdig.Markdown.Parse(body, activePipeline);
            var html = syntaxTree.ToHtml(activePipeline);
            var headings = ExtractHeadings(syntaxTree);
            var bodyParagraphText = ExtractParagraphText(syntaxTree);
            var fullText = ExtractWordCountText(syntaxTree);
            var wordCount = CountWords(fullText);
            var readingMinutes = Math.Max(1, (int)Math.Ceiling(wordCount / 220.0));
            var excerpt = BuildExcerpt(bodyParagraphText, 220);
            var slug = Path.GetFileNameWithoutExtension(filePath);
            var relativePath = rootDirectory is not null
                ? Path.GetRelativePath(rootDirectory, filePath).Replace('\\', '/')
                : Path.GetFileName(filePath);

            return new StropMarkdownDocument(
                Slug: slug,
                SourcePath: relativePath,
                FrontMatter: new Dictionary<string, string>(frontMatter, StringComparer.OrdinalIgnoreCase),
                RawMarkdown: body,
                Html: html,
                Excerpt: excerpt,
                WordCount: wordCount,
                ReadingMinutes: readingMinutes,
                Headings: headings);
        }

        /// <summary>Loads all matching Markdown files in a directory with typed front matter.</summary>
        public async Task<IReadOnlyList<StropMarkdownDocument<TFrontMatter>>> LoadDirectoryAsync<TFrontMatter>(
            string directoryPath,
            string searchPattern = "*.md",
            SearchOption searchOption = SearchOption.AllDirectories,
            MarkdownPipeline? pipeline = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
            if (!Directory.Exists(directoryPath))
            {
                return [];
            }

            var files = Directory.GetFiles(directoryPath, searchPattern, searchOption)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var docs = new List<StropMarkdownDocument<TFrontMatter>>();
            foreach (var file in files)
            {
                docs.Add(await LoadAsync<TFrontMatter>(file, pipeline, directoryPath, cancellationToken));
            }
            return docs;
        }

        /// <summary>Loads all matching Markdown files in a directory with untyped front matter.</summary>
        public async Task<IReadOnlyList<StropMarkdownDocument>> LoadDirectoryAsync(
            string directoryPath,
            string searchPattern = "*.md",
            SearchOption searchOption = SearchOption.AllDirectories,
            MarkdownPipeline? pipeline = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
            if (!Directory.Exists(directoryPath))
            {
                return [];
            }

            var files = Directory.GetFiles(directoryPath, searchPattern, searchOption)
                .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

            var docs = new List<StropMarkdownDocument>();
            foreach (var file in files)
            {
                docs.Add(await LoadAsync(file, pipeline, directoryPath, cancellationToken));
            }
            return docs;
        }

        internal static System.Text.Json.Nodes.JsonObject ReadFrontMatterNode(string filePath)
        {
            var (yaml, _) = SplitFrontMatter(File.ReadAllText(filePath));
            if (string.IsNullOrWhiteSpace(yaml))
            {
                return new System.Text.Json.Nodes.JsonObject();
            }
            var raw = new DeserializerBuilder().Build().Deserialize<object?>(yaml);
            return StropYamlNodes.ToNode(raw) as System.Text.Json.Nodes.JsonObject ?? new System.Text.Json.Nodes.JsonObject();
        }

        private static (string Yaml, string Body) SplitFrontMatter(string raw)
        {
            var normalized = raw.Replace("\r\n", "\n");
            if (!normalized.StartsWith("---\n", StringComparison.Ordinal))
            {
                return (string.Empty, raw);
            }

            var endMarker = normalized.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (endMarker < 0)
            {
                if (normalized.EndsWith("\n---", StringComparison.Ordinal))
                {
                    return (normalized[4..^4], string.Empty);
                }
                return (string.Empty, raw);
            }

            var yaml = normalized[4..endMarker];
            var body = normalized[(endMarker + 5)..].TrimStart('\n');
            return (yaml, body);
        }

        private static IReadOnlyList<MarkdownHeading> ExtractHeadings(Markdig.Syntax.MarkdownDocument document)
        {
            var headings = new List<MarkdownHeading>();
            foreach (var block in document.Descendants<HeadingBlock>())
            {
                var text = ExtractInlineText(block.Inline);
                var id = block.TryGetAttributes()?.Id ?? string.Empty;
                headings.Add(new MarkdownHeading(block.Level, text, id));
            }
            return headings;
        }

        private static string ExtractParagraphText(Markdig.Syntax.MarkdownDocument document)
        {
            var parts = new List<string>();
            foreach (var paragraph in document.Descendants<ParagraphBlock>())
            {
                var text = ExtractInlineText(paragraph.Inline);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    parts.Add(text);
                }
            }
            return string.Join(' ', parts);
        }

        private static string ExtractWordCountText(Markdig.Syntax.MarkdownDocument document)
        {
            var parts = new List<string>();
            foreach (var block in document.Descendants<LeafBlock>())
            {
                if (block.Inline is not null)
                {
                    var text = ExtractInlineText(block.Inline);
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        parts.Add(text);
                    }
                }
            }
            return string.Join(' ', parts);
        }

        private static string ExtractInlineText(ContainerInline? container)
        {
            if (container is null)
            {
                return string.Empty;
            }

            var writer = new StringWriter();
            foreach (var inline in container.FindDescendants<LiteralInline>())
            {
                writer.Write(inline.Content.ToString());
            }
            return writer.ToString().Trim();
        }

        private static int CountWords(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0;
            }
            return text.Split([' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Length;
        }

        private static string BuildExcerpt(string plainText, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(plainText) || plainText.Length <= maxLength)
            {
                return plainText;
            }

            var cut = plainText.LastIndexOf(' ', maxLength);
            if (cut <= 0)
            {
                cut = maxLength;
            }
            return $"{plainText[..cut].TrimEnd('.', ',', ';', ' ')}...";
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
                : throw new InvalidOperationException($"XML file '{filePath}' failed to deserialize into {typeof(T).Name}.");
        }

        /// <summary>Loads an XML file as an <see cref="XDocument"/>.</summary>
        public async Task<XDocument> LoadDocumentAsync(string filePath, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            await using var stream = File.OpenRead(filePath);
            return await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
        }

        /// <summary>Loads elements from an XML file and projects each to <typeparamref name="T"/>.</summary>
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
                typeof(System.Collections.IEnumerable).IsAssignableFrom(expectedType) ||
                expectedType.GetConstructor(Type.EmptyTypes) is not null)
            {
                value = null;
                return false;
            }

            var ctors = expectedType.GetConstructors(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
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
            {
                if (parameters[i].Name is { } pName)
                {
                    paramLookup[pName] = i;
                }
            }

            var extraProps = new List<(System.Reflection.PropertyInfo Prop, object? Val)>();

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
                        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.IgnoreCase);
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
            {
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
            }

            var instance = ctor.Invoke(args);
            foreach (var (prop, val) in extraProps)
            {
                prop.SetValue(instance, val);
            }

            value = instance;
            return true;
        }
    }

    private sealed class DateOnlyYamlConverter : IYamlTypeConverter
    {
        public bool Accepts(Type type) => type == typeof(DateOnly) || type == typeof(DateOnly?);

        public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
        {
            var scalar = parser.Consume<Scalar>();
            if (string.IsNullOrWhiteSpace(scalar.Value))
            {
                return type == typeof(DateOnly?) ? null : default(DateOnly);
            }
            return DateOnly.Parse(scalar.Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
        {
            if (value is DateOnly date)
            {
                emitter.Emit(new Scalar(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)));
            }
        }
    }

    private sealed class TimeOnlyYamlConverter : IYamlTypeConverter
    {
        public bool Accepts(Type type) => type == typeof(TimeOnly) || type == typeof(TimeOnly?);

        public object? ReadYaml(IParser parser, Type type, ObjectDeserializer rootDeserializer)
        {
            var scalar = parser.Consume<Scalar>();
            if (string.IsNullOrWhiteSpace(scalar.Value))
            {
                return type == typeof(TimeOnly?) ? null : default(TimeOnly);
            }
            return TimeOnly.Parse(scalar.Value, System.Globalization.CultureInfo.InvariantCulture);
        }

        public void WriteYaml(IEmitter emitter, object? value, Type type, ObjectSerializer serializer)
        {
            if (value is TimeOnly time)
            {
                emitter.Emit(new Scalar(time.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)));
            }
        }
    }
}
