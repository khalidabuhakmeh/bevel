using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace Bevel;

/// <summary>
///     Strict required-value check for dataset items (BEVEL092). Runs on the merged node before binding.
///     Required: constructor parameters without a default and non-nullable, and <c>required</c> members.
///     Optional: parameters with a default, nullable (<c>string?</c>, <c>int?</c>) members, and members Bevel fills
///     (Slug/SourcePath/RawMarkdown for Markdown, [Reference], [Process]).
/// </summary>
internal static class BevelRequired
{
    // Per-type plans: reflection, nullability and attribute discovery run once per item type, not per item.
    private sealed record Candidate(string Name, string TypeDisplay, bool IsParam);

    private static readonly ConcurrentDictionary<Type, Candidate[]> CheckPlans = new();
    private static readonly ConcurrentDictionary<Type, (PropertyInfo Property, string Name)[]> ProcessedPlans = new();

    // Members that are required by shape: a constructor parameter without a default and non-nullable, or a non-nullable
    // `required` member, in declaration order. [Reference] members are exempt. Which of them a dataset fills itself
    // (processors, Markdown's Slug/SourcePath/RawMarkdown) is decided per call.
    private static Candidate[] BuildCheckPlan(Type type)
    {
        var ctx = new NullabilityInfoContext();
        var refs = new HashSet<string>(
            AttributeDeclarations.Discover<ReferenceAttribute>(type).Select(static r => r.Name),
            StringComparer.OrdinalIgnoreCase);
        var list = new List<Candidate>();

        void Test(string name, Type t, bool optionalByDefault, bool nullable, bool isParam)
        {
            if (optionalByDefault || nullable || refs.Contains(name)) return;
            list.Add(new Candidate(name, Display(t), isParam));
        }

        var ctor = type.GetConstructor(Type.EmptyTypes) is null
            ? type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
                .OrderByDescending(static c => c.GetParameters().Length).FirstOrDefault()
            : null;
        var paramNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (ctor is not null)
            foreach (var p in ctor.GetParameters())
            {
                if (p.Name is null) continue;
                paramNames.Add(p.Name);
                Test(p.Name, p.ParameterType, p.HasDefaultValue, IsNullable(p.ParameterType, ctx.Create(p).WriteState),
                    true);
            }

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (paramNames.Contains(prop.Name) ||
                !prop.IsDefined(typeof(RequiredMemberAttribute), true)) continue;
            Test(prop.Name, prop.PropertyType, false, IsNullable(prop.PropertyType, ctx.Create(prop).WriteState),
                false);
        }

        return [.. list];
    }

    public static void Check(Type type, JsonObject obj, string dataset, string where, bool markdown,
        IReadOnlyList<ProcessorBinding> processors, bool typeProcessed, bool fileGlob = false)
    {
        if (typeProcessed) return; // a type-level processor fills the item in
        var plan = CheckPlans.GetOrAdd(type, static t => BuildCheckPlan(t));
        List<Candidate>? missing = null;
        foreach (var c in plan)
        {
            if (markdown && (c.Name.Equals("Slug", StringComparison.OrdinalIgnoreCase) ||
                             c.Name.Equals("SourcePath", StringComparison.OrdinalIgnoreCase) ||
                             c.Name.Equals("RawMarkdown", StringComparison.OrdinalIgnoreCase))) continue;
            if (fileGlob && c.Name.Equals("SourcePath", StringComparison.OrdinalIgnoreCase)) continue;
            if (IsProcessed(processors, c.Name) || BevelBinding.Find(obj, c.Name) is not null) continue;
            (missing ??= []).Add(c);
        }

        if (missing is null) return;
        var list = string.Join(", ", missing.Select(static m => $"'{m.Name}'"));
        var first = missing[0];
        var key = char.ToLowerInvariant(first.Name[0]) + first.Name[1..];
        var verb = missing.Count == 1 ? "is" : "are";
        var nullableHint = first.TypeDisplay.EndsWith('?') ? first.TypeDisplay : first.TypeDisplay + "?";
        throw new GroupException("BEVEL092",
            $"Dataset '{dataset}': {where}: {list} {verb} required but missing. Add '{key}:' to the data, give the " +
            $"{(first.IsParam ? "parameter" : "member")} a default value, or make it nullable ({nullableHint}).");
    }

    private static bool IsProcessed(IReadOnlyList<ProcessorBinding> processors, string name)
    {
        for (var i = 0; i < processors.Count; i++)
            if (string.Equals(processors[i].Member, name, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    private static (PropertyInfo Property, string Name)[] BuildProcessedPlan(Type type)
    {
        var ctx = new NullabilityInfoContext();
        var refs = new HashSet<string>(
            AttributeDeclarations.Discover<ReferenceAttribute>(type).Select(static r => r.Name),
            StringComparer.OrdinalIgnoreCase);
        var list = new List<(PropertyInfo, string)>();
        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.PropertyType.IsValueType || prop.GetIndexParameters().Length > 0 || !prop.CanRead ||
                refs.Contains(prop.Name)) continue;
            if (ctx.Create(prop).ReadState != NullabilityState.NotNull) continue;
            list.Add((prop, prop.Name));
        }

        return [.. list];
    }

    /// <summary>
    ///     After type-level processors ran: a non-nullable reference-type property that is still null is an error.
    ///     [Reference] members are exempt (they have their own rule). Value types are not checked (a default
    ///     cannot be told from a value).
    /// </summary>
    public static void CheckProcessed(Type type, object item, string dataset, string where)
    {
        var plan = ProcessedPlans.GetOrAdd(type, static t => BuildProcessedPlan(t));
        List<string>? bad = null;
        foreach (var (prop, name) in plan)
            if (prop.GetValue(item) is null)
                (bad ??= []).Add(name);

        if (bad is null) return;
        var list = string.Join(", ", bad.Select(static m => $"'{m}'"));
        throw new GroupException("BEVEL092",
            $"Dataset '{dataset}': {where}: {list} {(bad.Count == 1 ? "is" : "are")} still null after processors run. " +
            "Set it in the processor, give it a default value, or make it nullable (for example string?).");
    }

    private static bool IsNullable(Type t, NullabilityState state)
    {
        return Nullable.GetUnderlyingType(t) is not null || (!t.IsValueType && state == NullabilityState.Nullable);
    }

    private static string Display(Type t)
    {
        if (Nullable.GetUnderlyingType(t) is { } u) return Display(u) + "?";
        return t == typeof(string) ? "string" : t == typeof(int) ? "int" : t == typeof(bool) ? "bool" : t.Name;
    }
}
