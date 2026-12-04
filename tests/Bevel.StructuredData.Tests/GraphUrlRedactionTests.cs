using Bevel.StructuredData.Internal;

namespace Bevel.StructuredData.Tests;

public partial class GraphTests
{
    public static IEnumerable<object[]> SecretUrls() =>
        new[] { "mailto:user:secret@example.com?token=abc", "javascript:alert(document.cookie)", "data:text/html;base64,SECRET",
            "ftp://user:pass@host/x?k=v", "//user:pass@host/x?token=t", "relative/path?token=abc" }.Select(u => new object[] { u });

    [Theory]
    [MemberData(nameof(SecretUrls))]
    public async Task Invalid_url_secrets_do_not_reach_logs_or_exception(string url)
    {
        var node = new ArticleNode { Id = "/p#article", Headline = "h", Url = url };
        var live = Make();
        await Render(live, Nodes(node));
        Assert.Contains(live.Logs.Lines, l => l.Contains("BEVEL119"));
        AssertLogsClean(live, "secret", "pass@", "abc", "SECRET", "cookie", "token=t", "k=v");

        var ex = await Assert.ThrowsAnyAsync<Exception>(() => Render(Make(export: true), Nodes(node)));
        var text = Find(ex).ToString();
        foreach (var f in new[] { "secret", "pass@", "abc", "SECRET", "cookie", "token=t", "k=v" }) Assert.DoesNotContain(f, text);
    }
}
