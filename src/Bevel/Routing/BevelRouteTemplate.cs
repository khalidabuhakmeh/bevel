using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;

namespace Bevel;

/// <summary>
///     Parses route templates such as <c>/posts/{Slug}</c> and binds them against data items
///     or matches live ASP.NET Core <see cref="RouteValueDictionary" /> values.
/// </summary>
internal partial class BevelRouteTemplate
{
    // (runtime type, path segment) -> how to read that segment. Written by concurrent exports, so a ConcurrentDictionary;
    // the entries are immutable. A segment that resolves to nothing is cached too (null accessor).
    private static readonly ConcurrentDictionary<(Type Type, string Segment), MemberAccessor?> MemberCache = new();

    /// <summary>Clears cached route-token member accessors (used by .NET Hot Reload).</summary>
    internal static void ClearCache() => MemberCache.Clear();
    private readonly string[] _tokenNames;
    private readonly string[] _tokenPaths;
    private readonly List<RouteToken> _tokens;

    public BevelRouteTemplate(string pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        Pattern = NormalizeRoute(pattern);
        _tokens = ParseTokens(Pattern);
        LiveRoutePattern = BuildLiveRoutePattern(Pattern, _tokens);
        ValidateLivePattern(Pattern, LiveRoutePattern);
        _tokenNames = _tokens.Select(static t => t.Name).ToArray();
        _tokenPaths = _tokens.Select(static t => t.Path).ToArray();
    }

    public string Pattern { get; }

    /// <summary>
    ///     Route pattern stripped of formatting suffixes (e.g. <c>{Date:yyyy}</c> -> <c>{Date}</c>)
    ///     suitable for ASP.NET Core <c>MapGet</c>.
    /// </summary>
    public string LiveRoutePattern { get; }

    public IReadOnlyList<string> TokenNames => _tokenNames;

    /// <summary>Token property paths (without format suffixes), e.g. <c>Slug</c>, <c>Author.Handle</c>.</summary>
    public IReadOnlyList<string> TokenPaths => _tokenPaths;

    public bool HasTokens => _tokens.Count > 0;

    public string Bind(object? item)
    {
        if (_tokens.Count == 0) return Pattern;

        if (item is null)
            throw new InvalidOperationException($"Cannot bind route template '{Pattern}' against a null item.");

        var result = Pattern;
        foreach (var token in _tokens)
        {
            var rawValue = ResolveTokenValue(item, token.Path, _tokens.Count == 1);
            if (rawValue is null)
                throw new InvalidOperationException(
                    $"Route token '{{{token.Raw}}}' in pattern '{Pattern}' evaluated to null on '{item.GetType().Name}'.");

            var formatted = FormatValue(rawValue, token.Format);
            var encoded = EncodeSegment(formatted);
            result = result.Replace(token.Placeholder, encoded, StringComparison.Ordinal);
        }

        return NormalizeRoute(result);
    }

    /// <summary>
    ///     Returns the names of route tokens that cannot be resolved from <paramref name="values" /> (an item, anonymous
    ///     object or dictionary).
    /// </summary>
    public IReadOnlyList<string> GetMissingTokens(object? values)
    {
        if (_tokens.Count == 0) return [];
        if (values is null) return _tokenNames;
        List<string>? missing = null;
        foreach (var token in _tokens)
            if (ResolveTokenValue(values, token.Path, _tokens.Count == 1) is null)
                (missing ??= []).Add(token.Name);
        return missing is null ? [] : missing;
    }

    /// <summary>True when <see cref="GetMissingTokens" /> would return anything; allocates nothing.</summary>
    public bool HasMissingTokens(object? values)
    {
        if (_tokens.Count == 0) return false;
        if (values is null) return true;
        foreach (var token in _tokens)
            if (ResolveTokenValue(values, token.Path, _tokens.Count == 1) is null)
                return true;
        return false;
    }

    public bool Matches(object? item, RouteValueDictionary routeValues)
    {
        if (_tokens.Count == 0) return true;

        if (item is null) return false;

        foreach (var token in _tokens)
        {
            if (!routeValues.TryGetValue(token.ParameterName, out var actualObj) || actualObj is null) return false;

            var expectedObj = ResolveTokenValue(item, token.Path, _tokens.Count == 1);
            if (expectedObj is null) return false;

            var expected = FormatValue(expectedObj, token.Format);
            var actual = actualObj.ToString() ?? string.Empty;

            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(EncodeSegment(expected), actual, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    public static string NormalizeRoute(string route)
    {
        if (string.IsNullOrWhiteSpace(route)) return "/";

        var trimmed = route.Trim();
        if (!trimmed.StartsWith('/')) trimmed = "/" + trimmed;

        while (trimmed.Length > 1 && trimmed.EndsWith('/')) trimmed = trimmed[..^1];

        return trimmed;
    }

    private static object? ResolveTokenValue(object item, string path, bool allowPrimitiveDirect)
    {
        var type = item.GetType();
        if (allowPrimitiveDirect && IsSimpleType(type)) return item;

        // Almost every token is a single name; skip the Split for it.
        if (path.Length > 0 && path.IndexOf('.') < 0) return ReadSegment(item, path);

        var current = item;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current is null) return null;
            current = ReadSegment(current, segment);
        }

        return current;
    }

    private static object? ReadSegment(object current, string segment)
    {
        if (current is IDictionary<string, object?> objDict) return FindDictionaryValue(objDict, segment);
        if (current is IDictionary<string, string> strDict) return FindDictionaryValue(strDict, segment);

        var accessor = MemberCache.GetOrAdd((current.GetType(), segment), static key =>
        {
            var property = Array.Find(key.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
                p => string.Equals(p.Name, key.Segment, StringComparison.OrdinalIgnoreCase));
            if (property is not null) return new MemberAccessor(property, null);
            var field = key.Type.GetField(key.Segment,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return field is null ? null : new MemberAccessor(null, field);
        });
        if (accessor is null) return null;
        return accessor.Property is { } prop ? prop.GetValue(current) : accessor.Field!.GetValue(current);
    }

    private sealed record MemberAccessor(PropertyInfo? Property, FieldInfo? Field);

    private static object? FindDictionaryValue<TValue>(IDictionary<string, TValue> dict, string key)
    {
        if (dict.TryGetValue(key, out var exact)) return exact;

        foreach (var (k, v) in dict)
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                return v;

        return null;
    }

    private static string FormatValue(object value, string? format)
    {
        if (!string.IsNullOrEmpty(format) && value is IFormattable formattable)
            return formattable.ToString(format, CultureInfo.InvariantCulture);

        return value switch
        {
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset dto => dto.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    /// <summary>
    ///     Percent-encodes each <c>/</c>-separated part of <paramref name="value" /> with
    ///     <see cref="Uri.EscapeDataString(string)" />; empty parts (leading, trailing or doubled slashes) are dropped.
    /// </summary>
    internal static string EncodeSegment(string value)
    {
        if (value.Length == 0) return value;
        var slash = value.IndexOf('/');
        if (slash < 0) return Uri.EscapeDataString(value); // the common case: one part
        var builder = new System.Text.StringBuilder(value.Length + 8);
        var rest = value.AsSpan();
        while (!rest.IsEmpty)
        {
            var next = rest.IndexOf('/');
            var part = next < 0 ? rest : rest[..next];
            if (!part.IsEmpty)
            {
                if (builder.Length > 0) builder.Append('/');
                builder.Append(Uri.EscapeDataString(part.ToString()));
            }

            if (next < 0) break;
            rest = rest[(next + 1)..];
        }

        return builder.ToString();
    }

    private static bool IsSimpleType(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying.IsPrimitive
               || underlying.IsEnum
               || underlying == typeof(string)
               || underlying == typeof(decimal)
               || underlying == typeof(Guid)
               || underlying == typeof(DateOnly)
               || underlying == typeof(TimeOnly)
               || underlying == typeof(DateTime)
               || underlying == typeof(DateTimeOffset);
    }

    private static List<RouteToken> ParseTokens(string pattern)
    {
        var tokens = new List<RouteToken>();
        foreach (Match match in TokenRegex().Matches(pattern))
        {
            var raw = match.Groups[1].Value;
            // Catch-all markers ({*Path} / {**Path}) are routing syntax, not part of the property path.
            var star = raw.StartsWith("**", StringComparison.Ordinal) ? "**" : raw.StartsWith('*') ? "*" : "";
            var body = raw[star.Length..];
            var colonIdx = body.IndexOf(':');
            var path = colonIdx >= 0 ? body[..colonIdx] : body;
            var format = colonIdx >= 0 ? body[(colonIdx + 1)..] : null;
            var paramName = path.Replace('.', '_');
            tokens.Add(new RouteToken(raw, path, paramName, format, star));
        }

        return tokens;
    }

    private static string BuildLiveRoutePattern(string pattern, List<RouteToken> tokens)
    {
        var live = pattern;
        foreach (var token in tokens)
            live = live.Replace($"{{{token.Raw}}}", $"{{{token.CatchAll}{token.ParameterName}}}", StringComparison.Ordinal);
        return live;
    }

    private static void ValidateLivePattern(string pattern, string live)
    {
        if (!pattern.Contains("{*", StringComparison.Ordinal)) return;
        try
        {
            Microsoft.AspNetCore.Routing.Template.TemplateParser.Parse(live);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidOperationException(
                $"Route pattern '{pattern}' is not valid: {ex.Message.Split(" (Parameter", 2)[0]} " +
                "ASP.NET Core routing requires a catch-all token ({*Path}) to be the whole last segment, so a suffix such as " +
                "'{*Path}.png' is not supported. Use '/cards/{*Path}' where the item's Path value already ends with '.png', or a flat token like '/cards/{Slug}.png'.",
                ex);
        }
    }

    [GeneratedRegex(@"\{([^}]+)\}", RegexOptions.Compiled)]
    private static partial Regex TokenRegex();

    private sealed record RouteToken(string Raw, string Path, string ParameterName, string? Format, string CatchAll = "")
    {
        public string Name => Path;

        /// <summary><c>{Raw}</c>, as it appears in the pattern.</summary>
        public string Placeholder { get; } = $"{{{Raw}}}";
    }
}
