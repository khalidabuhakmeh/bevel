namespace Bevel.Images;

/// <summary>How a light and dark image pair is switched.</summary>
public enum BevelImageTheme
{
    /// <summary>One <c>&lt;picture&gt;</c> whose dark <c>&lt;source&gt;</c>s use <c>(prefers-color-scheme: dark)</c>. Needs no CSS.</summary>
    Media,

    /// <summary>
    ///     Two sibling <c>&lt;picture&gt;</c> elements marked <c>data-bevel-theme="light"</c> and <c>"dark"</c>. The site's CSS chooses which
    ///     one shows, so a manual theme toggle works.
    /// </summary>
    Attribute,
}
