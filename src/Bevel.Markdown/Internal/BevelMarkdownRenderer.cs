namespace Bevel.Markdown.Internal;

internal sealed class BevelMarkdownRenderer(IBevelMarkdown markdown, IServiceProvider services) : IBevelMarkdownRenderer
{
    public ValueTask<RenderedMarkdown> RenderAsync(string? source, BevelMarkdownRenderOptions? options = null, CancellationToken ct = default)
    {
        var text = source ?? string.Empty;
        var images = options?.OptimizeImages == false ? null : services.GetService(typeof(IBevelResponsiveImages)) as IBevelResponsiveImages;
        if (images is null || markdown is not BevelMarkdown builtIn)
        {
            return ValueTask.FromResult(markdown.Render(text, options?.AssetBase));
        }

        return builtIn.RenderAsync(text, options?.AssetBase, images, options?.ImageSizes, ct);
    }
}
