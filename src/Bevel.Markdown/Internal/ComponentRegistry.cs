using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace Bevel.Markdown.Internal;

internal sealed record ComponentParameterSpec(string Name, Type Type, bool Required, bool Supported);

internal sealed record ComponentSpec(string Name, Type Type, IReadOnlyList<ComponentParameterSpec> Parameters);

/// <summary>
///     Allow-list of <c>[MarkdownComponent]</c> types, built by reflection over the configured assemblies. Names are only
///     ever looked up in an internal dictionary; author-provided strings never reach <c>Type.GetType</c> or
///     <c>Activator</c>. Built lazily, once, on first use (so registration errors surface as BEVELMD006 on first use).
///     Trimming/AOT: discovery uses reflection over assemblies and component parameters, so the package is not
///     trim/AOT compatible; component types and their parameter properties must be preserved by the app.
///     Optional parameters of unsupported types (e.g. <c>RenderFragment</c>) are not settable from Markdown and are ignored;
///     <c>[EditorRequired]</c> ones of unsupported types are a BEVELMD006 error.
/// </summary>
internal sealed class ComponentRegistry
{
    private readonly Lazy<IReadOnlyDictionary<string, ComponentSpec>> _specs;

    public ComponentRegistry(BevelMarkdownOptions options, Func<Assembly, Type[]>? typesProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        _specs = new Lazy<IReadOnlyDictionary<string, ComponentSpec>>(
            () => Build(options, typesProvider ?? LoadTypes), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Registered tag names (ordinal order). Throws BEVELMD006 if the registry is invalid.</summary>
    public IReadOnlyCollection<string> Names => _specs.Value.Keys.Order(StringComparer.Ordinal).ToArray();

    public bool IsRegistered(string name) => name is not null && _specs.Value.ContainsKey(name);

    public ComponentSpec? Find(string name) => name is not null && _specs.Value.TryGetValue(name, out var s) ? s : null;

    private static Type[] LoadTypes(Assembly assembly)
    {
        try { return assembly.GetTypes(); }
        catch (ReflectionTypeLoadException e) { return e.Types.Where(static t => t is not null).ToArray()!; }
    }

    internal static IReadOnlyDictionary<string, ComponentSpec> Build(BevelMarkdownOptions options, Func<Assembly, Type[]> typesProvider)
    {
        var assemblies = new List<Assembly>(options.ComponentAssemblies);
        if (options.ScanEntryAssembly && Assembly.GetEntryAssembly() is { } entry) assemblies.Add(entry);

        var map = new Dictionary<string, ComponentSpec>(StringComparer.Ordinal);
        foreach (var assembly in assemblies.Distinct())
        {
            Type[] types;
            try { types = typesProvider(assembly); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(static t => t is not null).ToArray()!; }

            foreach (var type in types)
            {
                MarkdownComponentAttribute? attr;
                try { attr = type.GetCustomAttribute<MarkdownComponentAttribute>(inherit: false); }
                catch (Exception e) when (e is ArgumentException or TargetInvocationException or CustomAttributeFormatException)
                {
                    // The attribute constructor rejects non-PascalCase names; surface it as BEVELMD006 naming the type.
                    throw Registration($"{type.FullName} has an invalid [MarkdownComponent] name: {e.InnerException?.Message ?? e.Message}");
                }

                if (attr is null) continue;
                if (type.ContainsGenericParameters)
                {
                    throw Registration($"{type.FullName} is a generic component definition; generic component definitions can't be used from Markdown; mark a closed type.");
                }

                var spec = Describe(type, attr);
                if (map.TryGetValue(spec.Name, out var existing))
                {
                    throw Registration($"Both {existing.Type.FullName} and {type.FullName} are registered as <{spec.Name}>. Give one a different name: [MarkdownComponent(\"Other\")].");
                }

                map[spec.Name] = spec;
            }
        }

        return map;
    }

    internal static ComponentSpec Describe(Type type, MarkdownComponentAttribute attr)
    {
        var name = attr.Name ?? type.Name;
        if (!typeof(IComponent).IsAssignableFrom(type) || type.IsAbstract)
        {
            throw Registration($"{type.FullName} has [MarkdownComponent] but is not a concrete Razor component (IComponent).");
        }

        if (name.Length == 0 || !char.IsAsciiLetterUpper(name[0]) || !name.All(char.IsAsciiLetterOrDigit))
        {
            throw Registration($"{type.FullName} is named '{name}'. Markdown component names must be PascalCase letters and digits; use [MarkdownComponent(\"Name\")].");
        }

        var parameters = new List<ComponentParameterSpec>();
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var pa = p.GetCustomAttribute<ParameterAttribute>();
            if (pa is null || pa.CaptureUnmatchedValues || p.SetMethod is not { IsPublic: true }) continue;
            var required = p.GetCustomAttribute<EditorRequiredAttribute>() is not null;
            var supported = IsSupported(p.PropertyType);
            if (required && !supported)
            {
                throw Registration($"{type.FullName}.{p.Name} is [EditorRequired] but its type {p.PropertyType.Name} cannot be set from Markdown (supported: string, int, long, bool, double, decimal, enums and their nullables).");
            }

            parameters.Add(new ComponentParameterSpec(p.Name, p.PropertyType, required, supported));
        }

        return new ComponentSpec(name, type, parameters);
    }

    private static BevelMarkdownException Registration(string message) =>
        new(Diagnostics.BadComponentRegistration, Diagnostics.Format(Diagnostics.BadComponentRegistration, message));

    public static bool IsSupported(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type == typeof(string) || type == typeof(int) || type == typeof(long) || type == typeof(bool)
            || type == typeof(double) || type == typeof(decimal) || type.IsEnum;
    }
}
