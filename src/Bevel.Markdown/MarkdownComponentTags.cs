namespace Bevel.Markdown;

/// <summary>When Markdown component tags are recognized. Preview: shape may change before 1.0.</summary>
public enum MarkdownComponentTags
{
    /// <summary>Recognize tags only when at least one component is registered.</summary>
    Auto,

    /// <summary>Recognize tags even with no registered component, and defer binding to render time (for prebuild).</summary>
    Always,

    /// <summary>Never recognize tags.</summary>
    Off,
}
