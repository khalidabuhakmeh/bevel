namespace Bevel.SocialCards;

/// <summary>
///     Values the rendering pipeline resolves for a card (merged layout, text direction) and cascades to the template.
///     You never create or pass this type; read <see cref="SocialCardComponent.Layout"/> and <see cref="SocialCardComponent.Dir"/>.
/// </summary>
public sealed class SocialCardContext
{
    internal SocialCardContext(ResolvedSocialCardLayout layout, string dir)
    {
        Layout = layout;
        Dir = dir;
    }

    /// <summary>The fully merged layout.</summary>
    public ResolvedSocialCardLayout Layout { get; }

    /// <summary>The resolved <c>dir</c> attribute value (<c>auto</c>, <c>ltr</c> or <c>rtl</c>).</summary>
    public string Dir { get; }
}
