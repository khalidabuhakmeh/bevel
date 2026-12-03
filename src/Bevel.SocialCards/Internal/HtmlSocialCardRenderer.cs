using Microsoft.Extensions.Options;

namespace Bevel.SocialCards.Internal;

/// <summary>The default renderer: Razor template → standalone HTML → managed engine → PNG.</summary>
internal sealed class HtmlSocialCardRenderer(
    IOptions<BevelSocialCardOptions> options,
    SocialCardHtmlEngine engine,
    SocialCardAssets assets) : ISocialCardRenderer
{
    public SocialCardAssets Assets => assets;

    public SocialCardViewport Viewport(SocialCardRequest request) => new(request.Options.Width, request.Options.Height);

    public Task<string> BuildHtmlAsync(SocialCardRequest request, CancellationToken cancellationToken) =>
        SocialCardDocumentBuilder.BuildAsync(request.Card, request.Options, options.Value.Fonts.ToArray(), assets.Source, request.Services, cancellationToken);

    public async ValueTask<SocialCardRenderOutput> RenderHtmlAsync(string html, SocialCardViewport viewport, CancellationToken cancellationToken)
    {
        try
        {
            return await engine.RenderAsync(html, assets.Source, viewport, cancellationToken).ConfigureAwait(false);
        }
        catch (SocialCardRenderException ex)
        {
            throw new BevelSocialCardException(Diagnostics.RenderFailure, ex.Message, ex);
        }
    }

    public async ValueTask<SocialCardResult> RenderAsync(SocialCardRequest request, CancellationToken cancellationToken = default)
    {
        var html = await BuildHtmlAsync(request, cancellationToken).ConfigureAwait(false);
        var output = await RenderHtmlAsync(html, Viewport(request), cancellationToken).ConfigureAwait(false);
        return new SocialCardResult(output.Png);
    }
}
