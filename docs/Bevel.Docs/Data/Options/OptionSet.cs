namespace Bevel.Docs.Data;

/// <summary>One documented setting.</summary>
public sealed record OptionEntry(string Name, string Type, string Default, string Meaning, string Since);

/// <summary>A group of settings (<c>BevelOptions</c> or the MSBuild properties), one file in <c>Data/Options</c>.</summary>
[DataSource("Options", "Data/Options/*.yml")]
public sealed record OptionSet(
    string Id,
    string Title,
    string Kind,
    string Url,
    string Intro,
    IReadOnlyList<OptionEntry> Entries)
{
    /// <summary>Anchor id for an entry on the options page: <c>beveloptions-pathbase</c>.</summary>
    public static string AnchorFor(string setId, string name) => $"{setId}-{name}".ToLowerInvariant();
}
