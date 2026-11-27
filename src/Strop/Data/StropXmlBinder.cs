using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;

namespace Strop;

/// <summary>
/// Binds an <see cref="XElement"/> to a CLR type by matching constructor parameters (and settable properties)
/// case-insensitively to XML attributes, then to child element values.
/// </summary>
internal static class StropXmlBinder
{
    public static T Bind<T>(XElement element) => (T)Bind(typeof(T), element)!;

    public static object? Bind(Type type, XElement element)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(element);

        var ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        var parameters = ctors.Length == 0
            ? []
            : ctors.OrderByDescending(static c => c.GetParameters().Length).First().GetParameters();
        var ctor = ctors.Length == 0 ? null : ctors.OrderByDescending(static c => c.GetParameters().Length).First();

        if (ctor is null && !type.IsValueType)
        {
            throw new InvalidOperationException($"Type '{type.FullName}' has no public constructor to bind XML element '{element.Name.LocalName}'.");
        }

        var args = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var p = parameters[i];
            if (TryGetValue(element, p.Name!, out var raw))
            {
                args[i] = Convert(raw, p.ParameterType, p.Name!);
            }
            else if (p.HasDefaultValue)
            {
                args[i] = p.DefaultValue is DBNull ? null : p.DefaultValue;
            }
            else
            {
                args[i] = p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null;
            }
        }

        var instance = ctor is null ? Activator.CreateInstance(type)! : ctor.Invoke(args);

        // Bind settable properties that the constructor did not already cover
        // (e.g. a record's extra `init` properties alongside its positional parameters).
        var boundByCtor = new HashSet<string>(parameters.Select(static p => p.Name!), StringComparer.OrdinalIgnoreCase);
        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (boundByCtor.Contains(prop.Name) || prop.SetMethod is not { IsPublic: true } || prop.GetIndexParameters().Length > 0)
            {
                continue;
            }
            if (TryGetValue(element, prop.Name, out var raw))
            {
                prop.SetValue(instance, Convert(raw, prop.PropertyType, prop.Name));
            }
        }

        return instance;
    }

    private static bool TryGetValue(XElement element, string name, out string value)
    {
        var attr = element.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
        if (attr is not null)
        {
            value = attr.Value;
            return true;
        }

        var child = element.Elements().FirstOrDefault(e => string.Equals(e.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));
        if (child is not null)
        {
            value = child.Value;
            return true;
        }

        value = string.Empty;
        return false;
    }

    private static object? Convert(string raw, Type target, string memberName)
    {
        var underlying = Nullable.GetUnderlyingType(target);
        if (underlying is not null)
        {
            return string.IsNullOrWhiteSpace(raw) ? null : Convert(raw, underlying, memberName);
        }

        try
        {
            if (target == typeof(string)) return raw;
            if (target == typeof(object)) return raw;
            if (target.IsEnum) return Enum.Parse(target, raw.Trim(), ignoreCase: true);
            if (target == typeof(bool)) return bool.Parse(raw.Trim());
            if (target == typeof(Guid)) return Guid.Parse(raw.Trim());
            if (target == typeof(DateOnly)) return DateOnly.Parse(raw.Trim(), CultureInfo.InvariantCulture);
            if (target == typeof(TimeOnly)) return TimeOnly.Parse(raw.Trim(), CultureInfo.InvariantCulture);
            if (target == typeof(DateTime)) return DateTime.Parse(raw.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            if (target == typeof(DateTimeOffset)) return DateTimeOffset.Parse(raw.Trim(), CultureInfo.InvariantCulture);
            if (target == typeof(TimeSpan)) return TimeSpan.Parse(raw.Trim(), CultureInfo.InvariantCulture);

            var converter = TypeDescriptor.GetConverter(target);
            if (converter.CanConvertFrom(typeof(string)))
            {
                return converter.ConvertFromInvariantString(raw.Trim());
            }

            return System.Convert.ChangeType(raw.Trim(), target, CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or ArgumentException or OverflowException or NotSupportedException)
        {
            throw new InvalidOperationException($"Cannot convert XML value '{raw}' for '{memberName}' to {target.Name}.", ex);
        }
    }
}
