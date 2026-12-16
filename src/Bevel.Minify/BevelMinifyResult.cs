namespace Bevel.Minify;

/// <summary>The outcome of one minification.</summary>
/// <param name="Code">The resulting content: minified, or the original when <paramref name="Minified" /> is <c>false</c>.</param>
/// <param name="Minified">Whether the content was actually minified.</param>
/// <param name="Warnings">Non-fatal messages reported by NUglify.</param>
public sealed record BevelMinifyResult(string Code, bool Minified, IReadOnlyList<string> Warnings);
