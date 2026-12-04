namespace Bevel;

/// <summary>
///     Adds files to the export after every page has rendered and before the export commits. Contributed files are
///     checked for collisions like pages and assets, written with the site, recorded in <c>.bevel-output.json</c> (so
///     Bevel owns them: they are replaced when changed, deleted when no longer contributed, and never overwrite hand
///     edits). Register with <see cref="BevelExtensions.AddBevelExportFileContributor{TContributor}" />.
/// </summary>
public interface IBevelExportFileContributor
{
    /// <summary>
    ///     Adds files with <see cref="BevelExportContributionContext.Add" />. Contributors run in registration order,
    ///     in one scope per export. Throw to fail the export before anything is written.
    /// </summary>
    ValueTask ContributeAsync(BevelExportContributionContext context, CancellationToken cancellationToken);
}

/// <summary>What a contributor sees, and how it adds files.</summary>
public sealed class BevelExportContributionContext
{
    private readonly List<BevelContributedFile> _files = [];

    internal BevelExportContributionContext(string pathBase, IReadOnlyList<string> routes, IServiceProvider services)
    {
        PathBase = pathBase;
        Routes = routes;
        Services = services;
    }

    /// <summary>The site's <see cref="BevelOptions.PathBase" /> (empty when none).</summary>
    public string PathBase { get; }

    /// <summary>Every rendered route, in export order.</summary>
    public IReadOnlyList<string> Routes { get; }

    /// <summary>The service provider of the contributor's scope.</summary>
    public IServiceProvider Services { get; }

    /// <summary>The type of the contributor currently running (used to name the owner in errors).</summary>
    internal string CurrentOwner { get; set; } = "contributor";

    internal IReadOnlyList<BevelContributedFile> Files => _files;

    /// <summary>
    ///     Adds a file. <paramref name="relativeOutputPath" /> is relative to the output directory with <c>/</c>
    ///     separators (no leading slash, no <c>..</c>); <paramref name="sourceFilePath" /> is an existing file on disk,
    ///     which is copied (for example a cache entry).
    /// </summary>
    /// <param name="relativeOutputPath">Output path relative to the output directory.</param>
    /// <param name="sourceFilePath">Existing file on disk to copy.</param>
    /// <param name="contentType">Optional content type recorded in the manifest.</param>
    public void Add(string relativeOutputPath, string sourceFilePath, string? contentType = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativeOutputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        _files.Add(new BevelContributedFile(relativeOutputPath, sourceFilePath, contentType, CurrentOwner));
    }
}

internal sealed record BevelContributedFile(string RelativePath, string SourcePath, string? ContentType, string Owner);

/// <summary>
///     A contributed file's output path is already produced by a route, an asset or another contributor. Fails the
///     export before any write.
/// </summary>
public sealed class BevelExportCollisionException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    public BevelExportCollisionException(string path, string firstOwner, string secondOwner)
        : base(
            $"Output path '{path}' is produced by both {firstOwner} and {secondOwner}. Rename one of them, or change the contributor's output path.")
    {
        Path = path;
        FirstOwner = firstOwner;
        SecondOwner = secondOwner;
    }

    /// <summary>The colliding output path, relative to the output directory.</summary>
    public string Path { get; }

    /// <summary>Describes the first producer (already planned).</summary>
    public string FirstOwner { get; }

    /// <summary>Describes the contributor that collided.</summary>
    public string SecondOwner { get; }
}
