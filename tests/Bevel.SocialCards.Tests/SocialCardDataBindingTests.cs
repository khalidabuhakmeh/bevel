using System.Text.Json;
using System.Text.Json.Serialization;
using Bevel;

namespace Bevel.SocialCards.Tests;

public sealed record BoundPost
{
    public string Title { get; init; } = "";
    public SocialCardData? Card { get; init; }
}

public sealed class SocialCardDataBindingTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("social-card-bind");

    public void Dispose() => _dir.Delete(true);

    private string Write(string name, string text)
    {
        var p = Path.Combine(_dir.FullName, name);
        File.WriteAllText(p, text);
        return p;
    }

    private const string Yaml = """
        title: Post
        card:
          title: X
          description: D
          date: 2026-01-02T03:04:05+00:00
          tags: [a, b]
          template: launch
          style: gradient
          dir: rtl
          stylesheets: [cards/a.css]
          layout:
            showTags: false
            logoPosition: topRight
            titleMaxLines: 2
        """;

    private static void AssertFull(SocialCardData? card)
    {
        Assert.NotNull(card);
        Assert.Equal("X", card.Title);
        Assert.Equal("D", card.Description);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), card.Date);
        Assert.Equal(["a", "b"], card.Tags);
        Assert.Equal("launch", card.Template);
        Assert.Equal("gradient", card.Style);
        Assert.Equal("rtl", card.Dir);
        Assert.Equal(["cards/a.css"], card.Stylesheets!);
        Assert.NotNull(card.Layout);
        Assert.False(card.Layout.ShowTags);
        Assert.Equal(SocialCardLogoPosition.TopRight, card.Layout.LogoPosition);
        Assert.Equal(2, card.Layout.TitleMaxLines);
        Assert.Null(card.Layout.ShowFooter);
        Assert.Null(card.Layout.ShowDate);
        Assert.Null(card.Layout.DescriptionMaxLines);
    }

    [Fact]
    public async Task Yaml_file_binds()
    {
        var post = await BevelLoaders.Yaml.LoadAsync<BoundPost>(Write("p.yaml", Yaml), cancellationToken: TestContext.Current.CancellationToken);
        AssertFull(post.Card);
    }

    [Fact]
    public async Task Markdown_front_matter_binds()
    {
        var doc = await BevelLoaders.Markdown.LoadAsync<BoundPost>(Write("p.md", "---\n" + Yaml + "\n---\nBody"), cancellationToken: TestContext.Current.CancellationToken);
        AssertFull(doc.FrontMatter.Card);
    }

    [Fact]
    public async Task Json_file_binds_with_enum_names_case_insensitive()
    {
        const string json = """
            { "title": "Post", "card": { "title": "X", "description": "D", "date": "2026-01-02T03:04:05+00:00",
              "tags": ["a","b"], "template": "launch", "style": "gradient", "dir": "rtl", "stylesheets": ["cards/a.css"],
              "layout": { "showTags": false, "logoPosition": "topRight", "titleMaxLines": 2 } } }
            """;
        var post = await BevelLoaders.Json.LoadAsync<BoundPost>(Write("p.json", json), cancellationToken: TestContext.Current.CancellationToken);
        AssertFull(post.Card);
    }

    [Fact]
    public async Task Template_and_partial_layout_leave_other_members_null()
    {
        var post = await BevelLoaders.Yaml.LoadAsync<BoundPost>(Write("q.yaml",
            "title: P\ncard:\n  template: launch\n  layout:\n    showTags: false\n"), cancellationToken: TestContext.Current.CancellationToken);
        var card = post.Card!;
        Assert.Equal("launch", card.Template);
        Assert.False(card.Layout!.ShowTags);
        Assert.Null(card.Layout.LogoPosition);
        Assert.Null(card.Layout.ShowFooter);
        Assert.Null(card.Layout.ShowDate);
        Assert.Null(card.Layout.TitleMaxLines);
        Assert.Null(card.Layout.DescriptionMaxLines);
        Assert.Empty(card.Tags);
    }

    [Fact]
    public async Task Missing_card_is_null()
    {
        var post = await BevelLoaders.Yaml.LoadAsync<BoundPost>(Write("r.yaml", "title: P\n"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(post.Card);
    }

    [Fact]
    public void Prebuild_snapshot_json_round_trips()
    {
        // Same shape as Bevel's snapshot options (BevelJsonDefaults.SnapshotOptions): Web defaults, case-insensitive, string enums.
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = null,
            Converters = { new JsonStringEnumConverter() },
        };
        var card = new SocialCardData
        {
            Title = "T",
            Tags = ["a"],
            Date = DateTimeOffset.UnixEpoch,
            Layout = new SocialCardLayout { LogoPosition = SocialCardLogoPosition.BottomRight, ShowTags = false },
        };
        var back = JsonSerializer.Deserialize<SocialCardData>(JsonSerializer.Serialize(card, options), options)!;
        Assert.Equal(card.Title, back.Title);
        Assert.Equal(card.Tags, back.Tags);
        Assert.Equal(card.Layout, back.Layout);
        Assert.Equal(card.Date, back.Date);
    }

    public sealed record DerivedData : SocialCardData
    {
        public string? Badge { get; init; }
    }

    [Fact]
    public async Task Derived_record_binds_extra_members()
    {
        var p = Write("d.yaml", "title: T\nbadge: New\n");
        var d = await BevelLoaders.Yaml.LoadAsync<DerivedData>(p, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("New", d.Badge);
        Assert.Equal("T", d.Title);
        Assert.IsType<DerivedData>(d with { Template = "x" });
    }
}
