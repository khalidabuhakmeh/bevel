namespace Bevel.Markdown.Internal;

internal static class Diagnostics
{
    public const string MissingAtBuild = "BEVELMD001";
    public const string MissingAtRender = "BEVELMD002";

    public static string HelpUrl(string id) =>
        $"https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{id.ToLowerInvariant()}/";

    public static string Format(string id, string message) => $"error {id}: {message} Help: {HelpUrl(id)}";
}

/// <summary>Registered by AddBevelMarkdown; lets guards detect a missing registration.</summary>
internal sealed class BevelMarkdownMarker;
