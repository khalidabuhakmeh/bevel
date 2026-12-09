namespace Bevel.Git;

/// <summary>Which git data a lookup needs. Dates and the commit SHA are always collected; contributors only on request.</summary>
[Flags]
public enum GitFields
{
    /// <summary>Created date, last-modified date and last commit SHA.</summary>
    Dates = 1,

    /// <summary>Per-file contributors (adds author and co-author fields to the git log run).</summary>
    Contributors = 2
}
