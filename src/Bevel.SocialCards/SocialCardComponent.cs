using System.ComponentModel;
using System.Globalization;
using Bevel.SocialCards.Internal;
using Microsoft.AspNetCore.Components;

namespace Bevel.SocialCards;

/// <summary>
///     Base class for card templates (<c>@inherits SocialCardComponent</c>). Render <see cref="Card"/> using the resolved
///     <see cref="Layout"/> and <see cref="Dir"/>; load assets through <see cref="Asset(string)"/> so they are tracked and hashed.
/// </summary>
/// <example>
///     <code>
///     // MyCard.razor
///     @inherits SocialCardComponent
///     &lt;h1 dir="@Dir"&gt;@Card.Title&lt;/h1&gt;
///
///     // Program.cs — compiles only for SocialCardComponent types:
///     builder.Services.AddBevelSocialCards(o =&gt; o.UseTemplate&lt;MyCard&gt;());
///     </code>
/// </example>
public abstract class SocialCardComponent : ComponentBase
{
    /// <summary>The card data, already merged with mapping/site defaults.</summary>
    [Parameter, EditorRequired]
    public SocialCardData Card { get; set; } = default!;

    /// <summary>Set by the pipeline; not for use in your code.</summary>
    [CascadingParameter, EditorBrowsable(EditorBrowsableState.Never)]
    public SocialCardContext? Context { get; set; }

    /// <summary>The fully merged, non-null layout. Use this instead of <c>Card.Layout</c>.</summary>
    protected ResolvedSocialCardLayout Layout => Context?.Layout ?? SocialCardLayoutMerge.Resolve(Card?.Layout);

    /// <summary>The resolved <c>dir</c> value: <c>auto</c>, <c>ltr</c> or <c>rtl</c>.</summary>
    protected string Dir => Context?.Dir ?? SocialCardDir.Normalize(Card?.Dir);

    /// <summary>
    ///     Whether the package stylesheet (<c>social-card.css</c>) and the style preset are loaded before your stylesheets.
    ///     Override to <c>false</c> for a fully custom design.
    /// </summary>
    protected virtual bool IncludeBaseStyles => true;

    /// <summary>
    ///     Returns the loader URL (<c>/_card/assets/{path}</c>) for a file under the web root, so the file is tracked and its
    ///     hash enters the cache key.
    /// </summary>
    /// <param name="path">Path relative to the web root, for example <c>cards/logo.svg</c>.</param>
    protected static string Asset(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var p = path.Replace('\\', '/').TrimStart('/');
        if (!Internal.SocialCardPathPolicy.HasSafeStructure(p, allowLeadingSlash: false))
        {
            throw new ArgumentException("Asset paths cannot contain '..', drive letters, schemes or control characters.", nameof(path));
        }

        return FileSocialCardAssetSource.AssetPrefix + Internal.SocialCardPathPolicy.EscapePath(p);
    }

    /// <summary>Formats a date with the invariant culture; <c>null</c> gives an empty string.</summary>
    protected static string FormatDate(DateTimeOffset? date, string format = "MMM d, yyyy") =>
        date?.ToString(format, CultureInfo.InvariantCulture) ?? "";

    internal static bool ReadIncludeBaseStyles(Type template)
    {
        if (!typeof(SocialCardComponent).IsAssignableFrom(template))
        {
            throw new ArgumentException($"{template} does not derive from {nameof(SocialCardComponent)}.", nameof(template));
        }

        return ((SocialCardComponent)Activator.CreateInstance(template)!).IncludeBaseStyles;
    }
}

/// <summary>
///     Template base class with strongly typed card data (<c>@inherits SocialCardComponent&lt;MyCardData&gt;</c>).
///     Passing data that is not a <typeparamref name="TData"/> fails the render with BEVEL103.
/// </summary>
/// <typeparam name="TData">The data type, derived from <see cref="SocialCardData"/>.</typeparam>
public abstract class SocialCardComponent<TData> : SocialCardComponent where TData : SocialCardData
{
    /// <summary>The card data as <typeparamref name="TData"/>.</summary>
    public new TData Card => (TData)base.Card;

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (base.Card is not TData)
        {
            throw new BevelSocialCardException(Diagnostics.RenderFailure,
                $"Template {GetType().Name} expects card data of type {typeof(TData).Name}, but received {base.Card?.GetType().Name ?? "null"}. " +
                $"Return a {typeof(TData).Name} from the selector, or use a template that inherits SocialCardComponent.");
        }
    }
}
