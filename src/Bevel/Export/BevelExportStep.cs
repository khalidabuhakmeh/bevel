namespace Bevel;

/// <summary>
///     What a post-export step receives: where the site was written and what it contains.
/// </summary>
/// <param name="OutputDirectory">Absolute path of the directory the site was exported to.</param>
/// <param name="PathBase">The site's <see cref="BevelOptions.PathBase" /> (empty when none).</param>
/// <param name="SiteUrl">The site's <see cref="BevelOptions.SiteUrl" />, or <c>null</c>.</param>
/// <param name="Routes">
///     Every exported route (for example <c>/</c>, <c>/posts/hello</c>, <c>/rss.xml</c>), in export order. Static
///     assets are not routes.
/// </param>
/// <param name="Result">The full export result, including each file's path and content type.</param>
/// <param name="Services">The application's root service provider.</param>
public sealed record BevelExportContext(
    string OutputDirectory,
    string PathBase,
    string? SiteUrl,
    IReadOnlyList<string> Routes,
    BevelExportResult Result,
    IServiceProvider Services);

/// <summary>
///     A step that runs after a successful static export, for example to build a search index or check links. Register
///     it with <see cref="BevelExtensions.AddBevelExportStep{TStep}" />; for a one-liner use
///     <see cref="BevelOptions.AfterExport" />. Throw to fail the export.
/// </summary>
public interface IBevelExportStep
{
    /// <summary>Runs the step. Honor <paramref name="cancellationToken" />; throw to fail the export.</summary>
    Task RunAsync(BevelExportContext context, CancellationToken cancellationToken);
}
