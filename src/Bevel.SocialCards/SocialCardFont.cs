namespace Bevel.SocialCards;

/// <summary>A font file emitted as an <c>@font-face</c> rule in every card.</summary>
/// <param name="Family">CSS <c>font-family</c> name.</param>
/// <param name="Path">Font file (WOFF2, WOFF, TTF or OTF): absolute, or relative to the content root.</param>
/// <param name="Weight">CSS <c>font-weight</c> value or range, for example <c>700</c> or <c>100 900</c>.</param>
/// <param name="Style">CSS <c>font-style</c> value, for example <c>italic</c>.</param>
public sealed record SocialCardFont(string Family, string Path, string? Weight = null, string? Style = null);
