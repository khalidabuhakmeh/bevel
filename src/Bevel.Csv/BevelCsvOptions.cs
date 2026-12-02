namespace Bevel.Csv;

/// <summary>Options for the CSV/TSV reader.</summary>
public sealed class BevelCsvOptions
{
    /// <summary>Field delimiter. <c>null</c> means <c>,</c> for <c>.csv</c> and a tab for <c>.tsv</c>.</summary>
    public string? Delimiter { get; set; }

    /// <summary>Whether the first row holds column names. Without one, columns are named <c>Column1..N</c>.</summary>
    public bool HasHeaderRecord { get; set; } = true;

    /// <summary>
    ///     Converts integers and decimals to numbers (invariant culture), <c>true</c>/<c>false</c> to booleans and empty
    ///     fields to null. Values with leading zeros stay strings and dates are never inferred. When false, all values are strings.
    /// </summary>
    public bool InferTypes { get; set; } = true;

    /// <summary>Trims whitespace around fields.</summary>
    public bool TrimFields { get; set; }

    /// <summary>File extensions the reader handles, each with a leading dot.</summary>
    public IList<string> Extensions { get; set; } = [".csv", ".tsv"];
}
