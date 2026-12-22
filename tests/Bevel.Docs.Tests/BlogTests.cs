using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

public sealed class BlogTests
{
    private static BlogPost MakePost(
        string slug,
        DateOnly date,
        string? title = null,
        string? description = null,
        string? rawMarkdown = null,
        bool draft = false,
        string? seoTitle = null)
        => new(
            Title: title ?? slug,
            Description: description ?? "A short description.",
            Date: date,
            Slug: slug,
            SourcePath: $"{slug}.md",
            RawMarkdown: rawMarkdown ?? "Hello world.",
            SeoTitle: seoTitle,
            Draft: draft);

    [Fact]
    public void Visibility_hides_future_dated_and_draft_posts_in_production()
    {
        var today = new DateOnly(2026, 12, 22);
        var posts = new[]
        {
            MakePost("published-today", new DateOnly(2026, 12, 22)),
            MakePost("published-earlier", new DateOnly(2026, 12, 15)),
            MakePost("scheduled-next-week", new DateOnly(2026, 12, 29)),
            MakePost("draft-today", new DateOnly(2026, 12, 22), draft: true),
        };

        var prod = BlogVisibility.Visible(posts, includeUpcoming: false, today);
        Assert.Equal(["published-today", "published-earlier"], prod.Select(static p => p.Slug));

        var dev = BlogVisibility.Visible(posts, includeUpcoming: true, today);
        Assert.Equal(4, dev.Count);
        Assert.True(BlogVisibility.IsScheduled(posts[2], today));
        Assert.False(BlogVisibility.IsPublished(posts[2], today));
        Assert.False(BlogVisibility.IsPublished(posts[3], today));
    }

    [Fact]
    public void Neighbors_only_link_within_visible_posts()
    {
        var today = new DateOnly(2026, 12, 22);
        var built = BlogBuild.Build(
            [
                MakePost("first", new DateOnly(2026, 12, 15), title: "First"),
                MakePost("second", new DateOnly(2026, 12, 22), title: "Second"),
                MakePost("future", new DateOnly(2026, 12, 29), title: "Future"),
            ],
            [],
            null,
            new CollectingDiagnostics());

        var visible = BlogVisibility.Visible(built, includeUpcoming: false, today);
        var (older, newer) = BlogVisibility.Neighbors(visible, visible[0]);

        Assert.Equal("/blog/first/", older?.Url);
        Assert.Null(newer);
    }

    [Fact]
    public void Build_validates_front_matter_and_resolves_doc_xrefs()
    {
        var docs = DocsBuild.Build(
            [
                new DocPage("Get started", "Start here.", "_index", "get-started/_index.md", "Intro.", Order: 1),
                new DocPage("Quickstart", "Five minutes.", "quickstart", "get-started/quickstart.md", "Run it.", Order: 2),
            ],
            null,
            new CollectingDiagnostics());

        var diagnostics = new CollectingDiagnostics();
        var built = BlogBuild.Build(
            [
                MakePost("good", new DateOnly(2026, 12, 22),
                    rawMarkdown: "See [the quickstart](xref:get-started/quickstart)."),
                MakePost("long-desc", new DateOnly(2026, 12, 21),
                    description: new string('a', DocsBuild.MaxDescriptionLength + 1)),
                MakePost("missing-date", default),
            ],
            docs,
            null,
            diagnostics);

        var good = Assert.Single(built, static p => p.Slug == "good");
        Assert.Equal("/blog/good/", good.Url);
        Assert.Equal("blog-good", good.CardSlug);
        Assert.Contains("href=\"/get-started/quickstart/\"", good.BodyHtml);

        Assert.Contains(diagnostics.Entries, static d => !d.IsError && d.Code == "BLOG001");
        Assert.Contains(diagnostics.Entries, static d => d.IsError && d.Code == "BLOG003");
    }

    [Fact]
    public void HeadTitle_avoids_doubling_brand_name()
    {
        var plain = MakePost("a", new DateOnly(2026, 12, 22), title: "Static sites");
        var branded = MakePost("b", new DateOnly(2026, 12, 22), title: "Static sites",
            seoTitle: "Static sites with Bevel");

        Assert.Equal("Static sites — Bevel Blog", plain.HeadTitle);
        Assert.Equal("Static sites with Bevel", branded.HeadTitle);
    }

    private sealed class CollectingDiagnostics : IDocsDiagnostics
    {
        public List<(bool IsError, string Code, string Message)> Entries { get; } = [];

        public void Report(bool isError, string code, string message, string? file, int line, int column)
            => Entries.Add((isError, code, message));
    }
}
