namespace Bevel.Images.Internal;

/// <summary>The one HTML attribute-name rule shared by marker building and image markup writing.</summary>
internal static class HtmlAttributeName
{
    /// <summary>
    ///     True for a non-empty name with no whitespace, control character, quote, <c>&lt;</c>, <c>&gt;</c>, <c>/</c> or <c>=</c>
    ///     (the characters the HTML spec forbids in attribute names), so writing it can never inject another attribute or end the tag.
    /// </summary>
    public static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        foreach (var c in name)
            if (char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '\'' or '<' or '>' or '/' or '=') return false;
        return true;
    }
}
