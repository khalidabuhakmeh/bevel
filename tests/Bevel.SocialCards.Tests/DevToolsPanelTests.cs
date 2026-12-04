using Bevel.SocialCards.Internal;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Bevel.SocialCards.Tests;

public sealed class DevToolsPanelTests
{
    private sealed record Item(string Slug);

    private sealed class Env(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "t";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static SocialCardsDevToolsPanel Panel(SocialCardUrls urls, BevelSocialCardOptions? o = null, string pathBase = "") =>
        new(urls, Options.Create(o ?? new BevelSocialCardOptions()), new Env(Path.GetFullPath("/srv/site")), Options.Create(new BevelOptions { PathBase = pathBase }));

    private static DevToolsContext Ctx(string? path, string? itemType = null, object? item = null) => new()
    {
        Item = item,
        PagePath = path, Services = new ServiceCollection().BuildServiceProvider(),
        Route = path is null ? null : new DevToolsRouteSummary(path, true, null, true, null, itemType)
    };

    private static SocialCardUrls Seeded()
    {
        var urls = new SocialCardUrls();
        urls.RegisterItems(typeof(Item), "/og/{Slug}.png", _ => true).Name = "posts";
        urls.RegisterRoute("/og/home.png");
        return urls;
    }

    [Fact]
    public void Id_valid_and_registered()
    {
        Assert.True(DevToolsPanelId.IsValid(Panel(new SocialCardUrls()).Id));
        var sp = new ServiceCollection().AddSingleton<IHostEnvironment>(new Env(Path.GetFullPath("/x"))).AddBevelSocialCards().BuildServiceProvider();
        Assert.Contains(sp.GetServices<IBevelDevToolsPanel>(), p => p.Id == "socialcards.card");
    }

    [Fact]
    public async Task Site_summarizes_mappings_routes_and_relative_cache()
    {
        var r = await Panel(Seeded()).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        Assert.Equal(2, r.Count);
        var kv = r.Blocks.OfType<DevToolsKeyValueBlock>().Single();
        Assert.Contains(kv.Rows, x => x is { Label: "Cache directory", Value: "obj/bevel/social-card-cache" });
        Assert.Contains(kv.Rows, x => x is { Label: "Dimensions", Value: "1200 × 630 px" });
        Assert.DoesNotContain("/srv/site", string.Concat(kv.Rows.Select(x => x.Value)));
        Assert.Contains(r.Blocks.OfType<DevToolsLinkListBlock>().Single().Links, l => l.Href == "/og/home.png");
    }

    [Fact]
    public async Task Site_without_mappings_is_info()
    {
        var r = await Panel(new SocialCardUrls()).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        Assert.Equal(0, r.Count);
    }

    [Fact]
    public async Task Cache_outside_content_root_is_not_exposed()
    {
        var r = await Panel(new SocialCardUrls(), new BevelSocialCardOptions { CachePath = "/var/secret/cache" }).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        var v = r.Blocks.OfType<DevToolsKeyValueBlock>().Single().Rows.Single(x => x.Label == "Cache directory").Value;
        Assert.DoesNotContain("secret", v);
    }

    [Fact]
    public async Task Page_that_is_a_card_route_links_and_has_dimensions()
    {
        var r = await Panel(Seeded()).GetAsync(Ctx("/og/home.png"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        Assert.Equal("1200×630", r.Summary);
        Assert.Equal("/og/home.png", r.Blocks.OfType<DevToolsLinkListBlock>().Single().Links.Single().Href);
    }

    [Fact]
    public async Task Page_with_mapped_item_type_shows_pattern()
    {
        var r = await Panel(Seeded()).GetAsync(Ctx("/posts/a", nameof(Item)), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        Assert.Contains(r.Blocks.OfType<DevToolsKeyValueBlock>().Single().Rows, x => x.Value == "/og/{Slug}.png");
    }

    [Fact]
    public async Task Page_without_card_is_unavailable()
    {
        var r = await Panel(Seeded()).GetAsync(Ctx("/about", "Other"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        AssertPageHeadFirst(r);
        Assert.DoesNotContain(r.Blocks, b => b is DevToolsTextBlock t && t.Text.Contains("no social card", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Hostile_page_path_is_never_linked()
    {
        var urls = new SocialCardUrls();
        urls.RegisterRoute("//evil.example/x");
        var r = await Panel(urls).GetAsync(Ctx("//evil.example/x"), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        Assert.Empty(r.Blocks.OfType<DevToolsLinkListBlock>());
        var site = await Panel(urls).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.Empty(site.Blocks.OfType<DevToolsLinkListBlock>().SelectMany(l => l.Links));
    }

    [Fact]
    public async Task Hostile_mapping_name_and_pattern_are_sanitized()
    {
        var urls = new SocialCardUrls();
        urls.RegisterItems(typeof(Item), "/og/{Slug}\n\u202E.png", _ => true).Name = "n\r\nhttps://u:p@e.com/?k=SECRET";
        var r = await Panel(urls).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        var t = r.Blocks.OfType<DevToolsTableBlock>().Single();
        var s = string.Concat(t.Rows.SelectMany(x => x.Select(c => c.Text)));
        Assert.DoesNotContain("SECRET", s);
        Assert.DoesNotContain('\u202E', s);
        Assert.DoesNotContain('\n', s);
    }

    [Fact]
    public async Task Page_with_a_mapped_item_asks_the_toolbar_for_the_card_and_lists_the_mapping()
    {
        var r = await Panel(Seeded()).GetAsync(Ctx("/posts/a", nameof(Item), new Item("hello")), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Ok, r.Status);
        AssertPageHeadFirst(r);
        var rows = Details(r);
        Assert.Contains(rows, x => x is { Label: "Mapping", Value: "posts" });
        Assert.Contains(rows, x => x is { Label: "Route pattern", Value: "/og/{Slug}.png" });
        Assert.Contains(rows, x => x is { Label: "Card URL", Value: "/og/hello.png", Href: "/og/hello.png" });
        Assert.Contains(rows, x => x is { Label: "Dimensions", Value: "1200 × 630 px" });
    }

    [Fact]
    public async Task Page_with_an_item_that_has_no_card_shows_no_image()
    {
        var urls = new SocialCardUrls();
        urls.RegisterItems(typeof(Item), "/og/{Slug}.png", _ => false);
        var r = await Panel(urls).GetAsync(Ctx("/posts/a", nameof(Item), new Item("hello")), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        AssertPageHeadFirst(r);
        Assert.Empty(r.Blocks.OfType<DevToolsKeyValueBlock>()); // no mapping covers it: nothing to list
    }

    [Fact]
    public async Task Site_shows_up_to_24_thumbnails_and_a_plus_n_more()
    {
        var urls = new SocialCardUrls();
        var items = Enumerable.Range(0, 30).Select(i => (object?)new Item("s" + i)).ToList();
        urls.RegisterItems(typeof(Item), "/og/{Slug}.png", _ => true, () => items);
        var r = await Panel(urls).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        var grid = r.Blocks.OfType<DevToolsImageGridBlock>().Single();
        Assert.Equal(24, grid.Images.Count);
        Assert.All(grid.Images, i => Assert.StartsWith("/og/s", i.Src));
        Assert.Contains(r.Blocks.OfType<DevToolsTextBlock>(), t => t.Text == SocialCardsDevToolsPanel.MoreCardsNote);
    }

    [Fact]
    public async Task Image_sources_and_links_carry_the_path_base_but_text_stays_site_relative()
    {
        var panel = Panel(Seeded(), pathBase: "/docs");
        var page = await panel.GetAsync(Ctx("/posts/a", nameof(Item), new Item("a")), TestContext.Current.CancellationToken);
        AssertPageHeadFirst(page);
        var kv = Assert.IsType<DevToolsKeyValueBlock>(page.Blocks[1]);
        var cardUrl = Assert.Single(kv.Rows, r => r.Label == "Card URL");
        Assert.Equal("/og/a.png", cardUrl.Value);
        Assert.Equal("/docs/og/a.png", cardUrl.Href);

        var site = await panel.GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        var grid = Assert.Single(site.Blocks.OfType<DevToolsImageGridBlock>());
        Assert.All(grid.Images, i => Assert.StartsWith("/docs/og/", i.Src));
    }

    private static void AssertPageHeadFirst(DevToolsPanelResult r)
    {
        var head = Assert.IsType<DevToolsPageHeadBlock>(r.Blocks[0]);
        Assert.Equal(DevToolsPageHeadVariant.SocialImage, head.Variant);
        Assert.Empty(r.Blocks.OfType<DevToolsImageBlock>()); // the card shown is the one the page emits, read in the browser
    }

    private static IReadOnlyList<DevToolsKeyValueRow> Details(DevToolsPanelResult r) => r.Blocks.OfType<DevToolsKeyValueBlock>().Single().Rows;

    [Fact]
    public async Task Page_scope_hands_the_toolbar_the_card_routes_it_may_load_and_site_scope_has_no_block()
    {
        var urls = Seeded(); // /og/{Slug}.png mapping + the single route /og/home.png
        var r = await Panel(urls).GetAsync(Ctx("/posts/a", nameof(Item), new Item("hello")), TestContext.Current.CancellationToken);
        var head = Assert.IsType<DevToolsPageHeadBlock>(r.Blocks[0]);
        Assert.Contains("/og/home.png", head.LocalCardPaths!);
        Assert.Contains("/og/hello.png", head.LocalCardPaths!); // this page's membership-checked mapping URL
        Assert.DoesNotContain(head.LocalCardPaths!, p => p.StartsWith("http", StringComparison.Ordinal));
        var site = await Panel(urls).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(site.Blocks, b => b is DevToolsPageHeadBlock);
    }

    private sealed class Counter { public int Count; }

    private static IEnumerable<object?> Lazy(Counter c)
    {
        for (var i = 0; i < 1_000_000; i++) { c.Count++; yield return new Item("s" + i); }
    }

    private static SocialCardUrls LazyUrls(Counter c)
    {
        var urls = new SocialCardUrls();
        urls.RegisterItems(typeof(Item), "/og/{Slug}.png", _ => true, () => Lazy(c).ToList(),
            (max, ct) => Task.FromResult<IReadOnlyList<object?>>(Lazy(c).Take(max).ToList()));
        return urls;
    }

    [Fact]
    public async Task Site_with_a_million_item_lazy_source_reads_at_most_25_and_shows_more()
    {
        var c = new Counter();
        var r = await Panel(LazyUrls(c)).GetAsync(Ctx(null), TestContext.Current.CancellationToken);
        Assert.InRange(c.Count, 1, 25);
        Assert.Equal(24, r.Blocks.OfType<DevToolsImageGridBlock>().Single().Images.Count);
        Assert.Contains(r.Blocks.OfType<DevToolsTextBlock>(), t => t.Text == SocialCardsDevToolsPanel.MoreCardsNote);
    }

    [Fact]
    public void Single_routes_count_toward_max_and_cancellation_throws_without_enumerating()
    {
        var c = new Counter();
        var urls = LazyUrls(c);
        urls.RegisterRoute("/og/home.png");
        var (routes, more) = urls.SampleCards(24, TestContext.Current.CancellationToken);
        Assert.Equal(24, routes.Count);
        Assert.Equal("/og/home.png", routes[0]);
        Assert.True(more);
        Assert.InRange(c.Count, 1, 25);

        var c2 = new Counter();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() => LazyUrls(c2).SampleCards(24, cts.Token));
        Assert.Equal(0, c2.Count);
    }

    private static SocialCardUrls ListUrls(Counter c, int n)
    {
        var items = Enumerable.Range(0, n).Select(i => (object?)new Item("s" + i)).ToList();
        var urls = new SocialCardUrls();
        urls.RegisterItems(typeof(Item), "/og/{Slug}.png", _ => true, () => { c.Count += 1000; return items; },
            (max, ct) =>
            {
                var read = new List<object?>();
                foreach (var i in items.Take(max)) { ct.ThrowIfCancellationRequested(); c.Count++; read.Add(i); }
                return Task.FromResult<IReadOnlyList<object?>>(read);
            });
        return urls;
    }

    [Fact]
    public async Task Item_not_in_the_source_has_no_card_url()
    {
        var c = new Counter();
        var urls = ListUrls(c, 5);
        var r = await Panel(urls).GetAsync(Ctx("/extensions/", nameof(Item), new Item("nope")), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        AssertPageHeadFirst(r);
        Assert.Empty(r.Blocks.OfType<DevToolsKeyValueBlock>()); // not a member: no mapping URL is claimed
        Assert.Equal(SocialCardUrls.DevToolsBindStatus.NotCovered, (await urls.TryBindForDevTools(new Item("nope"), TestContext.Current.CancellationToken)).Status);
    }

    [Fact]
    public async Task Item_in_the_source_gets_its_url_and_a_cold_scan_is_bounded_and_leaves_the_cache_empty()
    {
        var c = new Counter();
        var urls = ListUrls(c, 5);
        var item = new Item("s3");
        var r = await Panel(urls).GetAsync(Ctx("/posts/a", nameof(Item), item), TestContext.Current.CancellationToken);
        AssertPageHeadFirst(r);
        Assert.Contains(Details(r), x => x is { Label: "Card URL", Value: "/og/s3.png" });
        Assert.InRange(c.Count, 1, 5);
        Assert.Equal("/og/s3.png", urls.ForItem(item)); // first full load happens here, proving the cache was still empty
        Assert.True(c.Count >= 1000);
    }

    [Fact]
    public async Task Warm_membership_cache_is_used_without_enumerating()
    {
        var c = new Counter();
        var urls = ListUrls(c, 5);
        var item = new Item("s2");
        Assert.Equal("/og/s2.png", urls.ForItem(item));
        c.Count = 0;
        var r = await urls.TryBindForDevTools(item, TestContext.Current.CancellationToken);
        Assert.Equal("/og/s2.png", r.Url);
        Assert.Equal(0, c.Count);
    }

    [Fact]
    public async Task Source_larger_than_the_bound_is_unknown_for_a_missing_item_and_reads_at_most_the_bound()
    {
        var c = new Counter();
        var urls = LazyUrls(c);
        var r = await Panel(urls).GetAsync(Ctx("/p", nameof(Item), new Item("missing")), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Info, r.Status);
        AssertPageHeadFirst(r);
        Assert.Contains(r.Blocks.OfType<DevToolsTextBlock>(), t => t.Text.Contains("more than 10,000 items"));
        Assert.InRange(c.Count, 1, SocialCardUrls.DevToolsMembershipBound);
    }

    [Fact]
    public async Task Cancelled_token_stops_the_scan()
    {
        var c = new Counter();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ListUrls(c, 5).TryBindForDevTools(new Item("s1"), cts.Token));
        Assert.Equal(0, c.Count);
    }

    [Fact]
    public async Task Page_card_lookup_matches_ForItem()
    {
        var c = new Counter();
        var urls = LazyUrls(c);
        var item = new Item("s5");
        var r = await Panel(urls).GetAsync(Ctx("/posts/a", nameof(Item), item), TestContext.Current.CancellationToken);
        Assert.InRange(c.Count, 1, SocialCardUrls.DevToolsMembershipBound);
        Assert.Contains(Details(r), x => x is { Label: "Card URL", Value: "/og/s5.png" });
        Assert.Equal("/og/s5.png", (await urls.TryBindForDevTools(item, TestContext.Current.CancellationToken)).Url);
    }

    [Fact]
    public async Task Page_item_covered_by_several_mappings_is_unavailable()
    {
        var urls = new SocialCardUrls();
        urls.RegisterItems(typeof(Item), "/a/{Slug}.png", _ => true);
        urls.RegisterItems(typeof(Item), "/b/{Slug}.png", _ => true);
        var r = await Panel(urls).GetAsync(Ctx("/p", nameof(Item), new Item("x")), TestContext.Current.CancellationToken);
        Assert.Equal(DevToolsPanelStatus.Warning, r.Status);
        AssertPageHeadFirst(r);
        await Assert.ThrowsAsync<BevelSocialCardException>(() => urls.TryBindForDevTools(new Item("x"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Ambiguity_counts_only_member_mappings()
    {
        var urls = new SocialCardUrls();
        var items = new List<object?> { new Item("x") };
        urls.RegisterItems(typeof(Item), "/a/{Slug}.png", _ => true, () => items, (m, ct) => Task.FromResult<IReadOnlyList<object?>>(items));
        urls.RegisterItems(typeof(Item), "/b/{Slug}.png", _ => true, () => [], (m, ct) => Task.FromResult<IReadOnlyList<object?>>([]));
        var r = await urls.TryBindForDevTools(new Item("x"), TestContext.Current.CancellationToken);
        Assert.Equal("/a/x.png", r.Url);
    }
}
