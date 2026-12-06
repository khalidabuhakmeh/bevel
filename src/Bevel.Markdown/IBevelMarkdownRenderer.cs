namespace Bevel.Markdown;

/// <summary>
///     Renders Markdown to the final HTML <c>&lt;MarkdownContent&gt;</c> emits: <c>![]()</c> images as responsive
///     <c>&lt;picture&gt;</c> markup, <c>&lt;img data-bevel-image&gt;</c> tags rewritten, and the path base applied.
///     Use it for Razor pages, RSS and feed builders, JSON and anywhere else the HTML must match the page.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why a separate, scoped service.</b> <see cref="IBevelMarkdown"/> is a singleton: its pipeline and parse
///         cache are shared and it is used from prebuild processors that run outside any render. Preparing images records
///         variants against the export (or dev run) of one render scope, so the service that does it must be scoped.
///         Putting the async render here keeps <see cref="IBevelMarkdown"/> safe to capture anywhere.
///     </para>
///     <para>
///         While a static export is running, from a scope that is neither part of the export nor the request scope of a live HTTP
///         request, when an image would need to be prepared, <see cref="RenderAsync"/> throws
///         <see cref="InvalidOperationException"/> instead of recording variants nothing will export. Otherwise variants are recorded
///         (export scope) or registered for development serving. Content without
///         images to optimize renders normally anywhere. When Bevel.Images is not registered, or
///         <see cref="BevelMarkdownRenderOptions.OptimizeImages"/> is <c>false</c>, the result equals
///         <see cref="IBevelMarkdown.Render"/>.
///     </para>
/// </remarks>
public interface IBevelMarkdownRenderer
{
    /// <summary>Renders <paramref name="markdown"/> (null is treated as empty), optimizing images when Bevel.Images is registered.</summary>
    /// <param name="markdown">The Markdown source.</param>
    /// <param name="options">Asset base and image settings, or <c>null</c> for none.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The final HTML and its headings, from one parse.</returns>
    /// <exception cref="InvalidOperationException">
    /// A static export is running and this scope is neither part of it nor a live request scope, so optimized variants would never be exported. Without a running
    /// export, variants are registered for development serving instead (see <c>IBevelImages</c>).
    /// </exception>
    ValueTask<RenderedMarkdown> RenderAsync(string? markdown, BevelMarkdownRenderOptions? options = null, CancellationToken ct = default);
}
