using System.Globalization;

namespace Bevel.Markdown.Internal;

/// <summary>A binding problem: diagnostic id plus message (without the source/line decoration).</summary>
internal sealed record BindProblem(string Id, string Message);

/// <summary>Result of binding: either <see cref="Type"/> + <see cref="Parameters"/>, or <see cref="Problems"/>.</summary>
internal sealed record BindResult(Type? Type, IReadOnlyDictionary<string, object?> Parameters, IReadOnlyList<BindProblem> Problems)
{
    public bool Success => Problems.Count == 0 && Type is not null;
}

/// <summary>Validates and converts <see cref="MarkdownSegment"/> parameters against the registry (invariant culture).</summary>
internal static class ComponentBinder
{
    private static readonly IReadOnlyDictionary<string, object?> NoParameters = new Dictionary<string, object?>();

    public static BindResult Bind(ComponentRegistry registry, MarkdownSegment segment)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(segment);
        var name = segment.Component ?? "";
        var spec = registry.Find(name);
        if (spec is null)
        {
            var known = registry.Names.Count == 0 ? "none" : string.Join(", ", registry.Names);
            return Fail(Diagnostics.UnknownComponent, $"Unknown component <{name}>. Registered components: {known}.");
        }

        var problems = new List<BindProblem>();
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var attr in segment.Parameters ?? [])
        {
            var p = spec.Parameters.FirstOrDefault(x => x.Name == attr.Name);
            if (p is null || !p.Supported)
            {
                var valid = string.Join(", ", spec.Parameters.Where(static x => x.Supported).Select(static x => x.Name));
                problems.Add(new(Diagnostics.BadComponentParameter,
                    $"<{name}> has no parameter '{attr.Name}' settable from Markdown. Settable: {(valid.Length == 0 ? "none" : valid)}."));
                continue;
            }

            if (values.ContainsKey(p.Name))
            {
                problems.Add(new(Diagnostics.BadComponentParameter, $"<{name}> sets parameter '{p.Name}' more than once."));
                continue;
            }

            if (TryConvert(p.Type, attr.Value, out var converted)) values[p.Name] = converted;
            else problems.Add(new(Diagnostics.BadComponentParameter,
                $"<{name}> parameter '{p.Name}' value '{attr.Value}' is not a valid {Describe(p.Type)}."));
        }

        foreach (var p in spec.Parameters)
        {
            if (p.Required && p.Supported && !values.ContainsKey(p.Name) && !problems.Any(x => x.Message.Contains($"'{p.Name}'", StringComparison.Ordinal)))
            {
                problems.Add(new(Diagnostics.BadComponentParameter, $"<{name}> is missing required parameter '{p.Name}'."));
            }
        }

        return problems.Count > 0 ? new(null, NoParameters, problems) : new(spec.Type, values, []);
    }

    private static BindResult Fail(string id, string message) => new(null, NoParameters, [new(id, message)]);

    private static string Describe(Type type)
    {
        var t = Nullable.GetUnderlyingType(type) ?? type;
        return t.IsEnum ? $"{t.Name} (one of {string.Join(", ", Enum.GetNames(t))})" : t.Name;
    }

    internal static bool TryConvert(Type type, string value, out object? result)
    {
        result = null;
        var nullable = Nullable.GetUnderlyingType(type);
        var t = nullable ?? type;
        var ci = CultureInfo.InvariantCulture;
        if (t == typeof(string)) { result = value; return true; }
        if (nullable is not null && value.Length == 0) return true;
        if (t == typeof(int) && int.TryParse(value, NumberStyles.Integer, ci, out var i)) { result = i; return true; }
        if (t == typeof(long) && long.TryParse(value, NumberStyles.Integer, ci, out var l)) { result = l; return true; }
        if (t == typeof(bool) && bool.TryParse(value, out var b)) { result = b; return true; }
        if (t == typeof(double) && double.TryParse(value, NumberStyles.Float, ci, out var d)) { result = d; return true; }
        if (t == typeof(decimal) && decimal.TryParse(value, NumberStyles.Number & ~NumberStyles.AllowThousands, ci, out var m)) { result = m; return true; }
        // Enums: exact, case-sensitive member names only; numeric values are rejected.
        if (t.IsEnum && Array.IndexOf(Enum.GetNames(t), value) >= 0) { result = Enum.Parse(t, value, ignoreCase: false); return true; }
        return false;
    }
}
