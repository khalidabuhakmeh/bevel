using System.Text.RegularExpressions;

namespace Bevel.Markdown;

/// <summary>
///     Allow-lists a component class for use from Markdown as a self-closing tag, e.g. <c>&lt;Name /&gt;</c>.
///     Preview: shape may change before 1.0.
/// </summary>
/// <param name="name">PascalCase tag name; defaults to the class name.</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed partial class MarkdownComponentAttribute(string? name = null) : Attribute
{
    /// <summary>The tag name, or <c>null</c> to use the class name. Must match <c>^[A-Z][A-Za-z0-9]*$</c>.</summary>
    public string? Name { get; } = name is null || NamePattern().IsMatch(name)
        ? name
        : throw new ArgumentException($"Component name '{name}' must be PascalCase (letters and digits, starting with A-Z).", nameof(name));

    [GeneratedRegex("^[A-Z][A-Za-z0-9]*$")]
    private static partial Regex NamePattern();
}
