namespace Bevel.Git;

/// <summary>Git history of source files, read once per scope from the <c>git</c> CLI. Never throws.</summary>
public interface IGitHistory
{
    /// <summary><c>true</c> when git runs and the project is inside a repository. May run git on first use.</summary>
    bool IsAvailable { get; }

    /// <summary>
    ///     Finds the history of a file. <paramref name="path" /> may be <c>@/</c> repo relative, absolute, or relative to the
    ///     dataset being loaded (the content root outside a load). Returns <c>null</c> when git has no history for it.
    /// </summary>
    GitFileInfo? Find(string path, GitFields fields = GitFields.Dates);

    /// <summary>Declares which fields will be needed, so later git runs collect them at once. Runs no git.</summary>
    void Request(GitFields fields);
}
