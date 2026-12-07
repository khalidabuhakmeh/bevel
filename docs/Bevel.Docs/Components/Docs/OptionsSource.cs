namespace Bevel.Docs.Components.Docs;

/// <summary>The option sets <c>&lt;OptionsTable For="…" /&gt;</c> can show. Each name is the <c>id</c> of a file in <c>Data/Options</c>.</summary>
public enum OptionsSource
{
    BevelOptions,
    MSBuild,
    BevelMarkdownOptions,
    IBevelMarkdown,
    RenderedMarkdown,
    MarkdownHeading,
    BevelMarkdownException,
    BevelMarkdownProcessors
}
