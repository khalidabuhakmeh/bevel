namespace Strop;

/// <summary>
///     Lightweight XML node model produced by declarative <c>strop.json</c> XML datasets.
/// </summary>
public sealed record StropXmlNode(
    string Name,
    string Value,
    IReadOnlyDictionary<string, string> Attributes,
    IReadOnlyList<StropXmlNode> Children);
