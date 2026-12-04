using System.Reflection;

namespace Bevel;

/// <summary>
///     Resolves where a member's Bevel attribute (<c>[GroupBy]</c>, <c>[Reference]</c>) is declared. A member may
///     declare it in
///     exactly one kind of place: on the property, or on constructor parameters. Several constructors may repeat the same
///     attribute (identical type and options); anything else is a conflict.
/// </summary>
internal static class AttributeDeclarations
{
    /// <summary>
    ///     Finds every member of <paramref name="type" /> that carries attribute <typeparamref name="T" /> on its
    ///     property or constructor parameters.
    /// </summary>
    public static List<Resolution<T>> Discover<T>(Type type) where T : Attribute
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance;
        var ctors = type.GetConstructors(flags).OrderByDescending(static c => c.GetParameters().Length).ToList();
        var names = new List<string>();
        // Array types declare constructors whose parameters have no name (int[] has int[](int)): skip those.
        foreach (var name in ctors.SelectMany(static c => c.GetParameters()).Select(static p => p.Name)
                     .OfType<string>()
                     .Concat(type.GetProperties(flags).Select(static p => p.Name)))
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                names.Add(name);

        var result = new List<Resolution<T>>();
        foreach (var name in names)
        {
            var prop = type.GetProperty(name, flags | BindingFlags.IgnoreCase);
            var parameters = ctors
                .SelectMany(c =>
                    c.GetParameters().Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                        .Select(p => (Ctor: c, Param: p)))
                .ToList();
            var propAttrs = prop?.GetCustomAttributes<T>().ToList() ?? [];
            var decls = parameters
                .SelectMany(x =>
                    x.Param.GetCustomAttributes<T>()
                        .Select(a => (Where: $"constructor parameter of {Signature(x.Ctor)}", Attr: a)))
                .ToList();
            if (propAttrs.Count == 0 && decls.Count == 0) continue;

            string? conflict = null;
            var attrs = new List<T>();
            const string Rule =
                "a member can have only one grouping, reference or processor attribute, declared in one place";
            if (propAttrs.Count > 0 && decls.Count > 0)
            {
                conflict =
                    $"{Rule}: {Describe(propAttrs[0])} is on the property and {Describe(decls[0].Attr)} is on a {decls[0].Where}. Declare it on the property or on the constructor parameters, not both.";
            }
            else if (propAttrs.Count > 1)
            {
                conflict = $"{Rule}: the property has {string.Join(" and ", propAttrs.Select(Describe))}.";
            }
            else
            {
                attrs.AddRange(propAttrs);
                foreach (var d in decls)
                    if (attrs.Count == 0)
                    {
                        attrs.Add(d.Attr);
                    }
                    else if (!Same(attrs[0], d.Attr))
                    {
                        var first = decls.First(x => ReferenceEquals(x.Attr, attrs[0]));
                        conflict =
                            $"{Rule}: {Describe(attrs[0])} on the {first.Where} conflicts with {Describe(d.Attr)} on the {d.Where}. Make them identical or declare it once.";
                        break;
                    }
            }

            result.Add(new Resolution<T>(name, prop, parameters.Count > 0 ? parameters[0].Param.ParameterType : null,
                attrs.Count > 0 ? attrs : [.. propAttrs, .. decls.Select(static d => d.Attr)], conflict));
        }

        return result;
    }

    /// <summary>Same attribute type and equal values for every public option.</summary>
    public static bool Same(Attribute a, Attribute b)
    {
        return a.GetType() == b.GetType()
               && a.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                   .Where(static p => p.Name != nameof(Attribute.TypeId) && p.GetIndexParameters().Length == 0)
                   .All(p => Equals(p.GetValue(a), p.GetValue(b)));
    }

    private static string Describe(Attribute a)
    {
        var name = a.GetType().Name;
        name = name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;
        if (a.GetType().IsGenericType)
            name = name[..name.IndexOf('`')] + "<" +
                   string.Join(", ", a.GetType().GetGenericArguments().Select(static t => t.Name)) + ">";
        var options = a.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.Name != nameof(Attribute.TypeId) && p.GetIndexParameters().Length == 0)
            .Select(p => (p.Name, Value: p.GetValue(a)))
            .Where(static x => x.Value is not null)
            .Select(static x => $"{x.Name} = {x.Value}");
        return $"[{name}({string.Join(", ", options)})]";
    }

    private static string Signature(ConstructorInfo ctor)
    {
        return
            $"{ctor.DeclaringType!.Name}({string.Join(", ", ctor.GetParameters().Select(static p => p.ParameterType.Name))})";
    }

    /// <summary>One resolved member: its attributes (deduplicated) and a conflict message, if any.</summary>
    public sealed record Resolution<T>(
        string Name,
        PropertyInfo? Property,
        Type? ParameterType,
        List<T> Attributes,
        string? Conflict) where T : Attribute;
}
