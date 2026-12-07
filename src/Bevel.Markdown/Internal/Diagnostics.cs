namespace Bevel.Markdown.Internal;

internal static class Diagnostics
{
    public const string MissingAtBuild = "BEVELMD001";
    public const string MissingAtRender = "BEVELMD002";
    public const string UnknownComponent = "BEVELMD003";
    public const string MalformedComponentTag = "BEVELMD004";
    public const string BadComponentParameter = "BEVELMD005";
    public const string BadComponentRegistration = "BEVELMD006";

    public static string HelpUrl(string id) =>
        $"https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{id.ToLowerInvariant()}/";

    public static string Format(string id, string message) => $"error {id}: {message} Help: {HelpUrl(id)}";

    public static string Format(string id, string message, string? source, int line) =>
        string.IsNullOrEmpty(source)
            ? $"error {id}: {message} (line {line} of the Markdown body) Help: {HelpUrl(id)}"
            : $"{source}({line},1): error {id}: {message} Help: {HelpUrl(id)}";
}

/// <summary>Registered by AddBevelMarkdown; lets guards detect a missing registration.</summary>
internal sealed class BevelMarkdownMarker;
