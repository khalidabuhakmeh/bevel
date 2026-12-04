using Bevel.Pagefind;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Tests;

public class PagefindSearchTests
{
    private sealed class PrefixLinks(string prefix) : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : IComponent => throw new NotSupportedException();
        public string Asset(string path) => prefix + path;
    }

    private static async Task<string> Render(string pathBase, string? subdir, Dictionary<string, object?> p)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<ISiteLinks>(new PrefixLinks(pathBase));
        var o = new BevelPagefindOptions();
        if (subdir is not null) o.OutputSubdirectory = subdir;
        services.AddSingleton(Options.Create(o));
        await using var sp = services.BuildServiceProvider();
        await using var r = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () =>
            (await r.RenderComponentAsync<PagefindSearch>(ParameterView.FromDictionary(p))).ToHtmlString());
    }

    [Fact]
    public async Task NonceIsRenderedOnScriptWhenSet()
    {
        var html = await Render("", null, new() { ["Nonce"] = "abc123" });
        Assert.Contains("<script type=\"module\" nonce=\"abc123\">", html);
        Assert.Contains("css.nonce = \"abc123\";", html);
        Assert.DoesNotContain("nonce=", await Render("", null, new()));
    }

    [Fact]
    public async Task DefaultsArePathBasePrefixed()
    {
        var html = await Render("/bevel", null, new());
        Assert.Contains("bundle-path=\"/bevel/pagefind/\"", html);
        Assert.Contains("base-url=\"/bevel/\"", html);
        Assert.Contains("data-pagefind-ignore", html);
        Assert.Contains("<pagefind-searchbox", html);
        Assert.Contains("Search is available on the published site.", html);
    }

    [Fact]
    public async Task NoPathBaseAndCustomSubdirectory()
    {
        var html = await Render("", "_search/idx", new());
        Assert.Contains("bundle-path=\"/_search/idx/\"", html);
        Assert.Contains("base-url=\"/\"", html);
    }

    [Fact]
    public async Task ModalAndAttributes()
    {
        var html = await Render("/bevel", null, new()
        {
            ["Mode"] = PagefindSearch.PagefindSearchMode.Modal,
            ["Placeholder"] = "Find",
            ["class"] = "nav-search",
            ["data-x"] = "1"
        });
        Assert.Contains("<pagefind-modal-trigger placeholder=\"Find\"", html);
        Assert.Contains("<pagefind-modal>", html);
        Assert.Contains("class=\"nav-search\"", html);
        Assert.Contains("data-x=\"1\"", html);
    }

    [Theory]
    [InlineData("", "/pagefind/", "/")]
    [InlineData("/bevel", "/bevel/pagefind/", "/bevel/")]
    [InlineData("/a/b", "/a/b/pagefind/", "/a/b/")]
    public async Task PathBase_variants_produce_bundle_path_and_base_url(string pathBase, string bundle, string baseUrl)
    {
        var html = await Render(pathBase, null, new());
        Assert.Contains($"bundle-path=\"{bundle}\"", html);
        Assert.Contains($"base-url=\"{baseUrl}\"", html);
    }
}
