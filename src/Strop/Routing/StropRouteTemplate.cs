using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;

namespace Strop;

/// <summary>
/// Parses route templates such as <c>/posts/{Slug}</c> and binds them against data items
/// or matches live ASP.NET Core <see cref="RouteValueDictionary"/> values.
/// </summary>
internal partial class StropRouteTemplate
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertyCache = new();
    private readonly List<RouteToken> _tokens;

    public StropRouteTemplate(string pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        Pattern = NormalizeRoute(pattern);
        _tokens = ParseTokens(Pattern);
        LiveRoutePattern = BuildLiveRoutePattern(Pattern, _tokens);
    }

    public string Pattern { get; }

    /// <summary>
    /// Route pattern stripped of formatting suffixes (e.g. <c>{Date:yyyy}</c> -> <c>{Date}</c>)
    /// suitable for ASP.NET Core <c>MapGet</c>.
    /// </summary>
    public string LiveRoutePattern { get; }

    public IReadOnlyList<string> TokenNames => _tokens.Select(static t => t.Name).ToList();

    /// <summary>Token property paths (without format suffixes), e.g. <c>Slug</c>, <c>Author.Handle</c>.</summary>
    public IReadOnlyList<string> TokenPaths => _tokens.Select(static t => t.Path).ToList();

    public bool HasTokens => _tokens.Count > 0;

    public string Bind(object? item)
    {
        if (_tokens.Count == 0)
        {
            return Pattern;
        }

        if (item is null)
        {
            throw new InvalidOperationException($"Cannot bind route template '{Pattern}' against a null item.");
        }

        var result = Pattern;
        foreach (var token in _tokens)
        {
            var rawValue = ResolveTokenValue(item, token.Path, _tokens.Count == 1);
            if (rawValue is null)
            {
                throw new InvalidOperationException(
                    $"Route token '{{{token.Raw}}}' in pattern '{Pattern}' evaluated to null on '{item.GetType().Name}'.");
            }

            var formatted = FormatValue(rawValue, token.Format);
            var encoded = EncodeSegment(formatted);
            result = result.Replace($"{{{token.Raw}}}", encoded, StringComparison.Ordinal);
        }

        return NormalizeRoute(result);
    }

    /// <summary>
    /// Returns the names of route tokens that cannot be resolved from <paramref name="values"/> (an item, anonymous object or dictionary).
    /// </summary>
    public IReadOnlyList<string> GetMissingTokens(object? values)
    {
        if (_tokens.Count == 0) return [];
        if (values is null) return _tokens.Select(static t => t.Name).ToList();
        return _tokens
            .Where(t => ResolveTokenValue(values, t.Path, _tokens.Count == 1) is null)
            .Select(static t => t.Name)
            .ToList();
    }

    public bool Matches(object? item, RouteValueDictionary routeValues)
    {
        if (_tokens.Count == 0)
        {
            return true;
        }

        if (item is null)
        {
            return false;
        }

        foreach (var token in _tokens)
        {
            if (!routeValues.TryGetValue(token.ParameterName, out var actualObj) || actualObj is null)
            {
                return false;
            }

            var expectedObj = ResolveTokenValue(item, token.Path, _tokens.Count == 1);
            if (expectedObj is null)
            {
                return false;
            }

            var expected = FormatValue(expectedObj, token.Format);
            var actual = actualObj.ToString() ?? string.Empty;

            if (!string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(EncodeSegment(expected), actual, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }

    public static string NormalizeRoute(string route)
    {
        if (string.IsNullOrWhiteSpace(route))
        {
            return "/";
        }

        var trimmed = route.Trim();
        if (!trimmed.StartsWith('/'))
        {
            trimmed = "/" + trimmed;
        }

        while (trimmed.Length > 1 && trimmed.EndsWith('/'))
        {
            trimmed = trimmed[..^1];
        }

        return trimmed;
    }

    private static object? ResolveTokenValue(object item, string path, bool allowPrimitiveDirect)
    {
        var type = item.GetType();
        if (allowPrimitiveDirect && IsSimpleType(type))
        {
            return item;
        }

        object? current = item;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (current is null)
            {
                return null;
            }

            if (current is IDictionary<string, object?> objDict)
            {
                current = FindDictionaryValue(objDict, segment);
                continue;
            }

            if (current is IDictionary<string, string> strDict)
            {
                current = FindDictionaryValue(strDict, segment);
                continue;
            }

            var currentType = current.GetType();
            var props = PropertyCache.GetOrAdd(
                currentType,
                static t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance));

            var prop = Array.Find(props, p => string.Equals(p.Name, segment, StringComparison.OrdinalIgnoreCase));
            if (prop is not null)
            {
                current = prop.GetValue(current);
                continue;
            }

            var field = currentType.GetField(segment, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (field is not null)
            {
                current = field.GetValue(current);
                continue;
            }

            return null;
        }

        return current;
    }

    private static object? FindDictionaryValue<TValue>(IDictionary<string, TValue> dict, string key)
    {
        if (dict.TryGetValue(key, out var exact))
        {
            return exact;
        }

        foreach (var (k, v) in dict)
        {
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
            {
                return v;
            }
        }

        return null;
    }

    private static string FormatValue(object value, string? format)
    {
        if (!string.IsNullOrEmpty(format) && value is IFormattable formattable)
        {
            return formattable.ToString(format, CultureInfo.InvariantCulture);
        }

        return value switch
        {
            DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateTimeOffset dto => dto.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }

    private static string EncodeSegment(string value)
    {
        var parts = value.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return string.Join('/', parts.Select(Uri.EscapeDataString));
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
            var colonIdx = raw.IndexOf(':');
            var path = colonIdx >= 0 ? raw[..colonIdx] : raw;
            var format = colonIdx >= 0 ? raw[(colonIdx + 1)..] : null;
            var paramName = path.Replace('.', '_');
            tokens.Add(new RouteToken(raw, path, paramName, format));
        }
        return tokens;
    }

    private static string BuildLiveRoutePattern(string pattern, List<RouteToken> tokens)
    {
        var live = pattern;
        foreach (var token in tokens)
        {
            live = live.Replace($"{{{token.Raw}}}", $"{{{token.ParameterName}}}", StringComparison.Ordinal);
        }
        return live;
    }

    [GeneratedRegex(@"\{([^}]+)\}", RegexOptions.Compiled)]
    private static partial Regex TokenRegex();

    private sealed record RouteToken(string Raw, string Path, string ParameterName, string? Format)
    {
        public string Name => Path;
    }
}
