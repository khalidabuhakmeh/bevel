namespace Bevel.SocialCards;

/// <summary>
///     Turns a resolved <see cref="SocialCardRequest"/> into a PNG. The default implementation renders the Razor template
///     as HTML; register your own (before or after <c>AddBevelSocialCards</c>) to draw cards some other way.
/// </summary>
public interface ISocialCardRenderer
{
    /// <summary>Renders one image.</summary>
    ValueTask<SocialCardResult> RenderAsync(SocialCardRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Returns strings that, together, identify every input of the image <see cref="RenderAsync"/> would draw for
    ///     <paramref name="request"/> (the request's own values, files you read, a code version, …), computed <em>before</em>
    ///     rendering. When the key is unchanged since the last run the persistent cache returns the stored PNG and
    ///     <see cref="RenderAsync"/> is skipped. The renderer type, template type, style and viewport are always mixed in.
    ///     The default returns <c>null</c>: the image is never cached and always rendered.
    /// </summary>
    ValueTask<IReadOnlyList<string>?> GetCacheKeyAsync(SocialCardRequest request, CancellationToken cancellationToken = default) =>
        new((IReadOnlyList<string>?)null);
}
