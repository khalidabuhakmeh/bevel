namespace Bevel;

/// <summary>
///     Rebuilds a panel result so that every string and link has gone through the dev tools sanitizer, whatever the
///     panel did. This is the single choke point before serialization and rendering.
/// </summary>
internal static class DevToolsResultSanitizer
{
    public const int MaxBlocks = 100;
    public const int MaxRows = 5000;
    public const int MaxColumns = 50;

    public static DevToolsPanelResult Sanitize(DevToolsPanelResult? result)
    {
        if (result is null)
            return new DevToolsPanelResult
            {
                Status = DevToolsPanelStatus.Unavailable, Freshness = DevToolsFreshness.Unknown, Summary = "No data"
            };

        var blocks = new List<DevToolsBlock>();
        foreach (var block in (result.Blocks ?? []).Take(MaxBlocks))
            if (Block(block) is { } b)
                blocks.Add(b);

        return result with
        {
            Status = Enum.IsDefined(result.Status) ? result.Status : DevToolsPanelStatus.Unavailable,
            Freshness = Enum.IsDefined(result.Freshness) ? result.Freshness : DevToolsFreshness.Unknown,
            Summary = result.Summary is null ? null : DevToolsText.Safe(result.Summary, 120),
            Count = result.Count is < 0 ? 0 : result.Count,
            Blocks = blocks
        };
    }

    private static string? Title(string? t)
    {
        return t is null ? null : DevToolsText.Safe(t, 120);
    }

    private static DevToolsTone Tone(DevToolsTone t)
    {
        return Enum.IsDefined(t) ? t : DevToolsTone.Neutral;
    }

    private static DevToolsBlock? Block(DevToolsBlock? block)
    {
        switch (block)
        {
            case DevToolsKeyValueBlock kv:
                return new DevToolsKeyValueBlock(
                    (kv.Rows ?? []).Where(static r => r is not null).Take(MaxRows).Select(static r =>
                        new DevToolsKeyValueRow(DevToolsText.Safe(r.Label, 120), DevToolsText.Safe(r.Value),
                            DevToolsUrl.SanitizeLink(r.Href))).ToList(), Title(kv.Title));
            case DevToolsTableBlock t:
                return new DevToolsTableBlock(
                    (t.Columns ?? []).Take(MaxColumns).Select(static c => DevToolsText.Safe(c, 120)).ToList(),
                    (t.Rows ?? []).Where(static r => r is not null).Take(MaxRows).Select(static r =>
                        (IReadOnlyList<DevToolsCell>)r.Where(static c => c is not null).Take(MaxColumns).Select(Cell)
                            .ToList()).ToList(), Title(t.Title));
            case DevToolsBadgeListBlock b:
                return new DevToolsBadgeListBlock(
                    (b.Badges ?? []).Where(static x => x is not null).Take(MaxRows).Select(static x =>
                        new DevToolsBadge(DevToolsText.Safe(x.Text, 120), Tone(x.Tone))).ToList(), Title(b.Title));
            case DevToolsTextBlock x:
                return new DevToolsTextBlock(DevToolsText.Safe(x.Text, 2000));
            case DevToolsLinkListBlock l:
                return new DevToolsLinkListBlock(
                    (l.Links ?? []).Where(static x => x is not null).Take(MaxRows).Select(static x =>
                            (Text: DevToolsText.Safe(x.Text, 200), Href: DevToolsUrl.SanitizeLink(x.Href)))
                        .Where(static x => x.Href is not null).Select(static x => new DevToolsLink(x.Text, x.Href!))
                        .ToList(), Title(l.Title));
            case DevToolsCodeBlock c:
                return new DevToolsCodeBlock(DevToolsText.SafeMultiline(c.Text),
                    c.Language is null ? null : DevToolsText.Safe(c.Language, 30));
            case DevToolsImageBlock i:
                return Image(i.Src, i.Alt, i.Width, i.Height, i.Caption) is { } img
                    ? new DevToolsImageBlock(img.Src, img.Alt, img.Width, img.Height, img.Caption, Title(i.Title))
                    : null;
            case DevToolsImageGridBlock g:
                return new DevToolsImageGridBlock(
                    (g.Images ?? []).Where(static x => x is not null).Take(MaxImages)
                        .Select(static x => Image(x.Src, x.Alt, x.Width, x.Height, x.Caption))
                        .Where(static x => x is not null).Select(static x => x!).ToList(), Title(g.Title));
            case DevToolsPageHeadBlock ph:
                return Enum.IsDefined(ph.Variant) ? new DevToolsPageHeadBlock(ph.Variant, LocalCardPaths(ph)) : null;
            case DevToolsItemListBlock il:
                return new DevToolsItemListBlock(
                    (il.Items ?? []).Where(static x => x is not null).Take(MaxRows).Select(Item).ToList(),
                    Title(il.Title));
            default:
                return null;
        }
    }

    public const int MaxImages = 100;
    public const int MaxLocalCardPaths = 64;

    /// <summary>Only for the social image variant: unique site-relative paths (at most 64, 300 characters each).</summary>
    private static IReadOnlyList<string>? LocalCardPaths(DevToolsPageHeadBlock block)
    {
        if (block.Variant != DevToolsPageHeadVariant.SocialImage || block.LocalCardPaths is null) return null;
        var list = new List<string>();
        foreach (var raw in block.LocalCardPaths)
        {
            if (list.Count >= MaxLocalCardPaths) break;
            if (raw is null || raw.Length > 300 || DevToolsUrl.SanitizePath(raw) is not { Length: <= 300 } p || p != raw) continue;
            if (!list.Contains(p, StringComparer.Ordinal)) list.Add(p);
        }

        return list;
    }

    private static int? Dim(int? v)
    {
        return v is >= 1 and <= 20000 ? v : null;
    }

    /// <summary>An image survives only with a site-relative src (<see cref="DevToolsUrl.SanitizePath" />).</summary>
    private static DevToolsImage? Image(string? src, string? alt, int? w, int? h, string? caption)
    {
        var safe = DevToolsUrl.SanitizePath(src);
        if (safe is null) return null;
        return new DevToolsImage(safe, DevToolsText.Safe(alt, 200), Dim(w), Dim(h),
            caption is null ? null : DevToolsText.Safe(caption, 200));
    }

    private static DevToolsItem Item(DevToolsItem i)
    {
        var href = i.Link is null ? null : DevToolsUrl.SanitizeLink(i.Link.Href);
        return new DevToolsItem(DevToolsText.Safe(i.Title, 200),
            i.Badge is null ? null : new DevToolsBadge(DevToolsText.Safe(i.Badge.Text, 60), Tone(i.Badge.Tone)),
            i.Code is null ? null : DevToolsText.Safe(i.Code, 60),
            i.Text is null ? null : DevToolsText.Safe(i.Text, 400),
            i.Meta is null ? null : DevToolsText.Safe(i.Meta, 200),
            i.Link is not null && href is not null ? new DevToolsLink(DevToolsText.Safe(i.Link.Text, 60), href) : null);
    }

    private static DevToolsCell Cell(DevToolsCell c)
    {
        var href = DevToolsUrl.SanitizeLink(c.Href);
        var kind = Enum.IsDefined(c.Kind) ? c.Kind : DevToolsCellKind.Text;
        if (kind == DevToolsCellKind.Link && href is null) kind = DevToolsCellKind.Text;
        return new DevToolsCell(DevToolsText.Safe(c.Text, 300), kind, href, Tone(c.Tone));
    }
}
