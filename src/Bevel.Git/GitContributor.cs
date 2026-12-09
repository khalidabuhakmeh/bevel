namespace Bevel.Git;

/// <summary>One person who changed a file.</summary>
/// <param name="Name">Display name (mailmap applied), from the person's most recent commit.</param>
/// <param name="Email">Email (mailmap applied). Empty only when git has none.</param>
/// <param name="Commits">Commits that touched the file, counting co-author trailers.</param>
public sealed record GitContributor(string Name, string Email, int Commits);
