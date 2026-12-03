namespace Bevel.SocialCards.Internal;

internal sealed record SocialCardResolved(SocialCardData Card, SocialCardOptionsSnapshot Snapshot);

/// <summary>
///     The precedence resolver. Per member, first non-null wins: card → mapping (explicit builder call, then
///     <c>WithDefaults</c>) → site (explicit option, then <c>o.Defaults</c>) → built-in. Layout merges per member.
///     Stylesheets append: site → mapping → card (package CSS and style preset are added by the document builder).
///     <c>Title</c>, <c>Description</c>, <c>Date</c> and <c>Tags</c> are never defaulted.
/// </summary>
internal static class SocialCardResolver
{
    public static SocialCardResolved Resolve(string routePath, SocialCardData card, SocialCardMappingConfig? mapping, BevelSocialCardOptions site)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (string.IsNullOrWhiteSpace(card.Title))
        {
            throw new BevelSocialCardException(Diagnostics.RenderFailure,
                $"The social card for route '{routePath}' has a blank Title. Return a non-empty Title from the selector (or return null to skip the page).");
        }

        ValidateCardPaths(routePath, card);

        var md = mapping?.Defaults;
        var sd = site.Defaults;

        var template = ResolveTemplate(routePath, card, mapping, site);
        var style = First(card.Style, mapping?.Style, md?.Style, site.Style, sd?.Style);
        var background = First(card.Background, mapping?.Background, md?.Background, site.Background, sd?.Background);
        var siteName = First(card.SiteName, md?.SiteName, site.SiteName, sd?.SiteName);
        var dir = SocialCardDir.Normalize(First(card.Dir, md?.Dir, sd?.Dir));
        var layout = SocialCardLayoutMerge.Resolve(card.Layout, md?.Layout, sd?.Layout);

        var backgroundFromCard = !string.IsNullOrWhiteSpace(card.Background);
        var sheets = new List<string>();
        sheets.AddRange(site.Stylesheets);
        if (sd?.Stylesheets is { } s1) sheets.AddRange(s1);
        if (mapping is not null) sheets.AddRange(mapping.Stylesheets);
        if (md?.Stylesheets is { } s2) sheets.AddRange(s2);
        var fromCard = new List<bool>(new bool[sheets.Count]);
        if (card.Stylesheets is { } s3)
        {
            sheets.AddRange(s3);
            fromCard.AddRange(s3.Select(static _ => true));
        }

        var resolvedLayout = new SocialCardLayout
        {
            LogoPosition = layout.LogoPosition,
            ShowFooter = layout.ShowFooter,
            ShowTags = layout.ShowTags,
            ShowDate = layout.ShowDate,
            TitleMaxLines = layout.TitleMaxLines,
            DescriptionMaxLines = layout.DescriptionMaxLines,
        };

        // `with` preserves a derived data type.
        var resolved = card with
        {
            SiteName = siteName,
            Style = style,
            Background = background,
            Dir = dir,
            Layout = resolvedLayout,
            Stylesheets = sheets.ToArray(),
        };

        var snapshot = new SocialCardOptionsSnapshot(site.Width, site.Height, template, layout, dir, style, background, sheets)
        {
            BackgroundFromCard = backgroundFromCard,
            StylesheetsFromCard = fromCard,
        };
        return new SocialCardResolved(resolved, snapshot);
    }

    /// <summary>Card data is untrusted (front matter, third-party content): strict path syntax, web root only (BEVEL110).</summary>
    private static void ValidateCardPaths(string route, SocialCardData card)
    {
        if (!string.IsNullOrWhiteSpace(card.Background) && !SocialCardPathPolicy.IsAllowedCardDataPath(card.Background))
        {
            throw Disallowed(route, "Background", card.Background);
        }

        foreach (var sheet in card.Stylesheets ?? [])
        {
            if (!SocialCardPathPolicy.IsAllowedCardDataPath(sheet)) throw Disallowed(route, "Stylesheets", sheet);
        }
    }

    private static BevelSocialCardException Disallowed(string route, string field, string value) =>
        new(Diagnostics.InvalidAssetPath,
            $"Social card route '{route}': the card's {field} path '{SocialCardPathPolicy.Describe(value)}' is not allowed. Card data may only name a relative path under the web root using letters, digits and - _ . / @ (no '..', no leading '/', no scheme, quotes, parentheses or markup).");

    private static Type? ResolveTemplate(string route, SocialCardData card, SocialCardMappingConfig? mapping, BevelSocialCardOptions site)
    {
        if (!string.IsNullOrWhiteSpace(card.Template)) return ByName(route, card.Template, site);
        if (mapping?.Template is { } mt) return mt;
        if (!string.IsNullOrWhiteSpace(mapping?.Defaults?.Template)) return ByName(route, mapping!.Defaults!.Template!, site);
        if (!string.IsNullOrWhiteSpace(site.Defaults?.Template)) return ByName(route, site.Defaults!.Template!, site);
        return site.SiteTemplate;
    }

    private static Type? ByName(string route, string name, BevelSocialCardOptions site)
    {
        name = name.Trim();
        if (string.Equals(name, BevelSocialCardOptions.DefaultTemplateName, StringComparison.OrdinalIgnoreCase)) return site.SiteTemplate;
        if (site.NamedTemplates.TryGetValue(name, out var type)) return type;
        var registered = site.NamedTemplates.Count == 0
            ? "none (register templates with AddTemplate<T>(name))"
            : string.Join(", ", site.NamedTemplates.Keys.Order(StringComparer.OrdinalIgnoreCase).Select(n => $"'{n}'"));
        throw new BevelSocialCardException(Diagnostics.UnknownTemplate,
            $"Route '{route}' asks for template '{name}', which is not registered. Registered templates: {registered}; 'default' selects the site template.");
    }

    private static string? First(params string?[] values)
    {
        foreach (var v in values)
        {
            if (!string.IsNullOrWhiteSpace(v)) return v;
        }

        return null;
    }
}
