namespace Bevel.Docs.Data.Markdown;

public enum ComponentParamType
{
    String,
    Int,
    Bool
}

/// <summary>One allowed parameter. <see cref="OneOf" /> (when set) restricts a string to those values.</summary>
public sealed record ComponentParamSpec(
    string Name,
    ComponentParamType Type,
    bool Required = false,
    IReadOnlyList<string>? OneOf = null);

/// <summary>
///     An embeddable component. <see cref="TypeName" /> is the full name of the Razor component; it is resolved at render
///     time (this file lives in <c>Data/</c>, which cannot reference Razor types).
/// </summary>
public sealed record ComponentSpec(string Name, string TypeName, IReadOnlyList<ComponentParamSpec> Params);

/// <summary>
///     The allow-list of components a Markdown page may embed as <c>&lt;Name Param="value" /&gt;</c>. Shared by the build-time
///     validation (<see cref="ComponentSegments" />) and the render-time <c>PageBody</c>. Adding a component = one entry here
///     plus the Razor file in <c>Components/Docs</c>.
/// </summary>
public static class ComponentRegistry
{
    private const string Ns = "Bevel.Docs.Components.Docs.";

    public static IReadOnlyList<ComponentSpec> All { get; } =
    [
        new("Since", Ns + "Since", [new("Version", ComponentParamType.String, true)]),
        new("DiagnosticTable", Ns + "DiagnosticTable", []),
        new("OptionsTable", Ns + "OptionsTable",
            [new("For", ComponentParamType.String, true, ["BevelOptions", "MSBuild", "BevelMarkdownOptions", "IBevelMarkdown", "RenderedMarkdown", "MarkdownHeading", "BevelMarkdownException", "BevelMarkdownProcessors"]),
             new("Only", ComponentParamType.String)]),
        new("Screenshot", Ns + "Screenshot",
        [
            new("Src", ComponentParamType.String, true),
            new("Alt", ComponentParamType.String, true),
            new("Caption", ComponentParamType.String),
            new("Dark", ComponentParamType.String)
        ]),
        new("TemplatePicker", Ns + "TemplatePicker", []),
        new("SocialCardBuilder", Ns + "SocialCardBuilder", [])
    ];

    public static string AllowedList => string.Join(", ", All.Select(static c => c.Name));

    public static ComponentSpec? Find(string name) => All.FirstOrDefault(c => c.Name == name);
}
