using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.AspNetCore.Components;

namespace Bevel;

/// <summary>
///     Convention-based binder that maps a data item's type and properties onto Razor <c>[Parameter]</c> properties.
/// </summary>
internal static class BevelConventionBinder
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> ComponentParameterCache = new();
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> ObjectPropertyCache = new();

    /// <summary>Clears cached parameter and property lookups (used by .NET Hot Reload).</summary>
    internal static void ClearCache()
    {
        ComponentParameterCache.Clear();
        ObjectPropertyCache.Clear();
    }
    private static readonly string[] PreferredItemParameterNames = ["Model", "Item", "Data", "Value"];

    public static Dictionary<string, object?> BindParameters(
        Type componentType,
        object? item = null,
        object? explicitParameters = null)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var componentParams = GetComponentParameters(componentType);

        if (item is not null && componentParams.Length > 0)
        {
            var itemType = item.GetType();
            var matchedByType = componentParams
                .Where(p => p.PropertyType.IsAssignableFrom(itemType))
                .ToArray();

            var marked =
                matchedByType.FirstOrDefault(static p => p.GetCustomAttribute<ModelAttribute>() is not null);
            if (marked is not null)
            {
                result[marked.Name] = item;
            }
            else if (matchedByType.Length == 1)
            {
                result[matchedByType[0].Name] = item;
            }
            else if (matchedByType.Length > 1)
            {
                var preferred = matchedByType.FirstOrDefault(p =>
                    PreferredItemParameterNames.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
                if (preferred is not null) result[preferred.Name] = item;
            }

            var itemProps = ObjectPropertyCache.GetOrAdd(
                itemType,
                static t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance));

            foreach (var compParam in componentParams)
            {
                if (result.ContainsKey(compParam.Name)) continue;

                var matchingProp = Array.Find(itemProps, p =>
                    p.GetIndexParameters().Length == 0 &&
                    string.Equals(p.Name, compParam.Name, StringComparison.OrdinalIgnoreCase) &&
                    compParam.PropertyType.IsAssignableFrom(p.PropertyType));

                if (matchingProp is not null) result[compParam.Name] = matchingProp.GetValue(item);
            }
        }

        if (explicitParameters is not null)
        {
            var overrides = BevelResults.ToParameterDictionary(explicitParameters);
            if (overrides is not null)
                foreach (var (key, value) in overrides)
                    result[key] = value;
        }

        return result;
    }

    private static PropertyInfo[] GetComponentParameters(Type componentType)
    {
        return ComponentParameterCache.GetOrAdd(
            componentType,
            static t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(static p => p.CanWrite && p.GetCustomAttribute<ParameterAttribute>() is not null)
                .ToArray());
    }
}
