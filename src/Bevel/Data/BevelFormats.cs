using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bevel;

/// <summary>
///     Teaches Bevel to read one or more file formats for <see cref="DataSourceAttribute" /> datasets. A reader turns
///     the text of a file into a JSON node tree, and Bevel does the rest (binding, required members, <c>[Unique]</c>,
///     <c>[Reference]</c>, processors, groups, input tracking). Implementations must be thread-safe and are
///     created once per build.
/// </summary>
/// <remarks>
///     Register a reader with <see cref="BevelFormatExtensions.AddBevelFormat{TReader}" /> in your
///     <see cref="IBevelDataStartup" />, or declare a public class with a parameterless (or DI-injectable) constructor
///     in <c>Data/**/*.cs</c> and Bevel finds it on its own.
/// </remarks>
public interface IBevelFormatReader
{
    /// <summary>
    ///     File extensions this reader handles, each with a leading dot (for example <c>".toml"</c>). Matching ignores case.
    /// </summary>
    IReadOnlyCollection<string> Extensions { get; }

    /// <summary>
    ///     Parses one file. Return a <see cref="JsonObject" /> for a single item or a <see cref="JsonArray" /> of objects
    ///     for a list, exactly like a JSON or YAML file. Throw <see cref="BevelFormatException" /> for a problem in the
    ///     file; any other exception is reported the same way, without a line.
    /// </summary>
    JsonNode? Read(BevelFormatSource source);
}

/// <summary>One file handed to an <see cref="IBevelFormatReader" />.</summary>
public sealed class BevelFormatSource
{
    internal BevelFormatSource(string path, string text, BevelLoadContext context)
    {
        Path = path;
        Text = text;
        Context = context;
    }

    /// <summary>Absolute path of the file. It is already tracked as a build input.</summary>
    public string Path { get; }

    /// <summary>File contents as text (UTF-8 byte order mark removed).</summary>
    public string Text { get; }

    /// <summary>
    ///     The load context, for non-fatal findings: <see cref="BevelLoadContext.ReportWarning" /> and
    ///     <see cref="BevelLoadContext.ReportError" /> (pass <see cref="Path" /> and a line), and <see cref="BevelLoadContext.Log" />.
    /// </summary>
    public BevelLoadContext Context { get; }
}

/// <summary>
///     Thrown by an <see cref="IBevelFormatReader" /> when a file is invalid. Bevel reports it as BEVEL099 with the
///     file path and, when given, the line and column.
/// </summary>
public sealed class BevelFormatException : Exception
{
    /// <summary>Creates the exception. <paramref name="line" /> and <paramref name="column" /> are 1-based; 0 means unknown.</summary>
    public BevelFormatException(string message, int line = 0, int column = 0, Exception? inner = null)
        : base(message, inner)
    {
        Line = line;
        Column = column;
    }

    /// <summary>1-based line, or 0.</summary>
    public int Line { get; }

    /// <summary>1-based column, or 0.</summary>
    public int Column { get; }
}

/// <summary>Registration of format readers on the build-time service collection.</summary>
public static class BevelFormatExtensions
{
    /// <summary>
    ///     Registers <typeparamref name="TReader" /> so datasets can load the extensions it handles. Call it from
    ///     <see cref="IBevelDataStartup.ConfigureServices" />. A second reader for the same extension is an error
    ///     (BEVEL100); a reader for <c>.json</c>, <c>.yaml</c> or <c>.yml</c> is an error unless you pass
    ///     <paramref name="replaceBuiltIn" /> = <c>true</c>. Readers for the soft built-in extensions <c>.jsonl</c>,
    ///     <c>.ndjson</c>, <c>.env</c> and <c>.ini</c> silently replace Bevel's own. <c>.md</c>, <c>.markdown</c> and <c>.xml</c> cannot be replaced.
    /// </summary>
    public static IServiceCollection AddBevelFormat<TReader>(this IServiceCollection services,
        bool replaceBuiltIn = false) where TReader : class, IBevelFormatReader
    {
        ArgumentNullException.ThrowIfNull(services);
        if (IsRegistered(services, typeof(TReader))) return services;
        services.AddSingleton<IBevelFormatReader, TReader>();
        services.AddSingleton(new BevelFormatRegistration(typeof(TReader), replaceBuiltIn));
        services.TryAddSingleton<BevelFormatRegistry>();
        return services;
    }

    private static bool IsRegistered(IServiceCollection services, Type readerType)
    {
        return services.Any(d => d.ServiceType == typeof(BevelFormatRegistration) &&
                                 d.ImplementationInstance is BevelFormatRegistration r && r.ReaderType == readerType);
    }

    /// <summary>The reader types in <paramref name="assembly" /> that Bevel registers on its own (visible, concrete, non-generic).</summary>
    internal static IEnumerable<Type> DiscoverReaders(Assembly assembly)
    {
        return assembly.GetTypes()
            .Where(static t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false } &&
                               (t.IsPublic || t.IsNestedPublic) && typeof(IBevelFormatReader).IsAssignableFrom(t))
            .OrderBy(static t => t.FullName, StringComparer.Ordinal);
    }

    /// <summary>Registers a discovered reader type unless a startup already registered it.</summary>
    internal static void AddDiscoveredReader(this IServiceCollection services, Type readerType)
    {
        if (IsRegistered(services, readerType)) return;
        services.AddSingleton(typeof(IBevelFormatReader), readerType);
        services.AddSingleton(new BevelFormatRegistration(readerType, false));
        services.TryAddSingleton<BevelFormatRegistry>();
    }
}

internal interface IBuiltInFormatReader;

internal sealed record BevelFormatRegistration(Type ReaderType, bool ReplaceBuiltIn);

/// <summary>Maps extensions to readers: the built-in JSON and YAML readers plus every registered reader.</summary>
internal sealed class BevelFormatRegistry
{
    private static readonly string[] ReservedExtensions = [".md", ".markdown", ".xml"];
    private static readonly string[] BuiltInExtensions = [".json", ".yaml", ".yml"];

    // Soft built-ins (.jsonl, .ndjson, .env, .ini) are deliberately absent from BuiltInExtensions: a user reader
    // replaces them without replaceBuiltIn. Two user readers for one of them still clash through `owners`.

    internal static BevelFormatRegistry Default { get; } = new();

    private readonly Dictionary<string, IBevelFormatReader> _readers = new(StringComparer.OrdinalIgnoreCase);

    public BevelFormatRegistry() : this([], [])
    {
    }

    public BevelFormatRegistry(IEnumerable<IBevelFormatReader> readers,
        IEnumerable<BevelFormatRegistration> registrations)
    {
        foreach (var r in new IBevelFormatReader[]
                 {
                     new JsonFormatReader(), new YamlFormatReader(), new JsonLinesFormatReader(),
                     new DotEnvFormatReader(), new IniFormatReader()
                 })
        foreach (var e in r.Extensions)
            _readers[e] = r;

        var replace = registrations.Where(static r => r.ReplaceBuiltIn).Select(static r => r.ReaderType).ToHashSet();
        var owners = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase);
        foreach (var reader in readers)
        {
            var type = reader.GetType();
            if (reader.Extensions is null || reader.Extensions.Count == 0)
                throw new GroupException("BEVEL100",
                    $"Format reader '{type.FullName}' handles no extensions. Return at least one extension with a leading dot, for example \".toml\", from Extensions.");
            foreach (var raw in reader.Extensions)
            {
                var ext = raw?.Trim().ToLowerInvariant() ?? "";
                if (ext.Length < 2 || ext[0] != '.' || ext.IndexOfAny(['*', '?', '/', '\\']) >= 0)
                    throw new GroupException("BEVEL100",
                        $"Format reader '{type.FullName}' declares the extension '{raw}'. An extension needs a leading dot and a name, for example \".toml\".");
                if (ReservedExtensions.Contains(ext))
                    throw new GroupException("BEVEL100",
                        $"Format reader '{type.FullName}' cannot handle '{ext}'. Bevel reads Markdown and XML itself and does not allow replacing them.");
                if (owners.TryGetValue(ext, out var other))
                    throw new GroupException("BEVEL100",
                        $"Format readers '{other.FullName}' and '{type.FullName}' both handle '{ext}'. Register one reader per extension.");
                if (BuiltInExtensions.Contains(ext) && !replace.Contains(type))
                    throw new GroupException("BEVEL100",
                        $"Format reader '{type.FullName}' handles '{ext}', which Bevel already reads. To replace the built-in reader, register it with AddBevelFormat<{type.Name}>(replaceBuiltIn: true).");
                owners[ext] = type;
                _readers[ext] = reader;
            }
        }
    }

    public bool TryGet(string extension, out IBevelFormatReader reader)
    {
        return _readers.TryGetValue(extension, out reader!);
    }

    /// <summary>Every extension Bevel can load, sorted, including Markdown and XML.</summary>
    public string Describe()
    {
        return string.Join(", ", _readers.Keys.Concat(ReservedExtensions).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(static e => e, StringComparer.Ordinal));
    }

    private sealed class JsonFormatReader : IBevelFormatReader, IBuiltInFormatReader
    {
        public IReadOnlyCollection<string> Extensions { get; } = [".json"];

        public JsonNode? Read(BevelFormatSource source)
        {
            return BevelBinding.ParseJson(source.Text);
        }
    }

    private sealed class YamlFormatReader : IBevelFormatReader, IBuiltInFormatReader
    {
        public IReadOnlyCollection<string> Extensions { get; } = [".yaml", ".yml"];

        public JsonNode? Read(BevelFormatSource source)
        {
            return BevelYamlNodes.ParseText(source.Text);
        }
    }
}
