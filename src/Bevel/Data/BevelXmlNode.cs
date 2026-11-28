namespace Bevel;

/// <summary>
///     Lightweight XML node model produced by declarative <c>bevel.json</c> XML datasets.
/// </summary>
public sealed record BevelXmlNode(
    string Name,
    string Value,
    IReadOnlyDictionary<string, string> Attributes,
    IReadOnlyList<BevelXmlNode> Children);
