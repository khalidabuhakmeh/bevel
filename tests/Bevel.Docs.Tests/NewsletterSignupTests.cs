using Bevel.Docs.Components;
using Bevel.Docs.Components.Layout;
using Bevel.Docs.Data;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.Docs.Tests;

public sealed class NewsletterSignupTests
{
    private static async Task<string> RenderAsync<T>(Dictionary<string, object?> parameters, IConfiguration? config = null)
        where T : Microsoft.AspNetCore.Components.IComponent
    {
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config ?? new ConfigurationBuilder().Build());
        services.AddSingleton<ISiteLinks>(new StubSiteLinks());
        services.AddSingleton<ISiteData>(new SiteData());
        await using var sp = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var view = Microsoft.AspNetCore.Components.ParameterView.FromDictionary(parameters);
            return (await renderer.RenderComponentAsync<T>(view)).ToHtmlString();
        });
    }

    [Fact]
    public async Task Renders_loops_form_with_default_endpoint_list_and_accessibility_attributes()
    {
        var html = await RenderAsync<NewsletterSignup>(new()
        {
            ["Placement"] = "home",
            ["Variant"] = "band",
        });

        Assert.Contains("data-pagefind-ignore", html, StringComparison.Ordinal);
        Assert.Contains($"action=\"{NewsletterSignup.DefaultEndpoint}\"", html, StringComparison.Ordinal);
        Assert.Contains($"name=\"mailingLists\" value=\"{NewsletterSignup.DefaultMailingListId}\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"source\" value=\"getbevel.dev:home\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"userGroup\" value=\"Newsletter\"", html, StringComparison.Ordinal);
        Assert.Contains("data-newsletter-hp", html, StringComparison.Ordinal);
        Assert.Contains("id=\"newsletter-email-home\"", html, StringComparison.Ordinal);
        Assert.Contains("for=\"newsletter-email-home\"", html, StringComparison.Ordinal);
        Assert.Contains("newsletter--band bevel", html, StringComparison.Ordinal);
        Assert.Contains("<h2 class=\"newsletter__title\" id=\"newsletter-heading-home\">", html, StringComparison.Ordinal);
        Assert.Contains("role=\"status\"", html, StringComparison.Ordinal);
        Assert.Contains("role=\"alert\"", html, StringComparison.Ordinal);
        Assert.Contains("Check your inbox to confirm your subscription.", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Honors_configured_endpoint_and_list_id()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Docs:Newsletter:Endpoint"] = "https://app.loops.so/api/newsletter-form/customform123",
                ["Docs:Newsletter:MailingListId"] = "customlist456",
            })
            .Build();

        var html = await RenderAsync<NewsletterSignup>(new()
        {
            ["Placement"] = "blog-post",
            ["Variant"] = "article",
            ["UseHeading"] = false,
        }, config);

        Assert.Contains("action=\"https://app.loops.so/api/newsletter-form/customform123\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"mailingLists\" value=\"customlist456\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"source\" value=\"getbevel.dev:blog-post\"", html, StringComparison.Ordinal);
        Assert.Contains("<p class=\"newsletter__title\" id=\"newsletter-heading-blog-post\">", html, StringComparison.Ordinal);
        Assert.DoesNotContain("bevel\"", html.Split('\n')[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Footer_renders_newsletter_above_footer_by_default_and_omits_when_disabled()
    {
        var withForm = await RenderAsync<Footer>(new());
        var sectionIdx = withForm.IndexOf("<section class=\"site-newsletter\"", StringComparison.Ordinal);
        var footerIdx = withForm.IndexOf("<footer class=\"site-footer\"", StringComparison.Ordinal);
        Assert.True(sectionIdx >= 0 && footerIdx > sectionIdx, "Expected newsletter section to render before <footer>.");
        Assert.Contains("data-newsletter-placement=\"footer\"", withForm, StringComparison.Ordinal);
        Assert.Contains("<h2 class=\"newsletter__title\" id=\"newsletter-heading-footer\">", withForm, StringComparison.Ordinal);

        var customPlacement = await RenderAsync<Footer>(new()
        {
            ["NewsletterPlacement"] = "blog-post",
        });
        Assert.Contains("data-newsletter-placement=\"blog-post\"", customPlacement, StringComparison.Ordinal);
        Assert.Contains("name=\"source\" value=\"getbevel.dev:blog-post\"", customPlacement, StringComparison.Ordinal);

        var withoutForm = await RenderAsync<Footer>(new()
        {
            ["ShowNewsletter"] = false,
        });
        Assert.DoesNotContain("site-newsletter", withoutForm, StringComparison.Ordinal);
        Assert.DoesNotContain("data-newsletter-form", withoutForm, StringComparison.Ordinal);
    }

    private sealed class StubSiteLinks : ISiteLinks
    {
        public string Asset(string path) => path;
        public string To(object item) => "/";
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => "/";
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => "/";
        public string RewriteHtmlLinks(string html) => html;
    }
}
