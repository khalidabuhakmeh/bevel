using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Bevel.Tests.DevTools;

public sealed class ToolbarInjectionTests
{
    private const string Tag = "data-bevel-devtools";

    private static void Pages(WebApplication app)
    {
        static async Task Html(HttpContext c, string body, int status = 200, string type = "text/html; charset=utf-8")
        {
            c.Response.StatusCode = status;
            c.Response.ContentType = type;
            await c.Response.WriteAsync(body);
        }

        app.Use(async (c, next) =>
        {
            var p = c.Request.Path.Value ?? "";
            switch (p)
            {
                case "/t/nobody": await Html(c, "<html><p>hi</p></html>"); break;
                case "/t/multi": await Html(c, "<body><pre>&lt;/body&gt; </body> tail</pre></body>\n"); break;
                case "/t/upper": await Html(c, "<HTML><BODY>x</BODY></HTML>"); break;
                case "/t/404": await Html(c, "<body>nf</body>", 404); break;
                case "/t/500": await Html(c, "<body>err</body>", 500); break;
                case "/t/json": await Html(c, "{\"a\":1}", 200, "application/json"); break;
                case "/t/gzip":
                    c.Response.Headers.ContentEncoding = "gzip";
                    await Html(c, "<body>z</body>");
                    break;
                case "/t/length":
                    c.Response.ContentType = "text/html";
                    c.Response.ContentLength = 21;
                    await c.Response.WriteAsync("<body>exactly</body>x");
                    break;
                case "/t/big": await Html(c, "<body>" + new string('a', ToolbarInjectionMiddleware.MaxBuffer + 10) + "</body>"); break;
                case "/t/nonce":
                    c.Items["csp-nonce"] = "a\"b<c>&";
                    await Html(c, "<body>n</body>");
                    break;
                case "/t/chunks":
                    c.Response.ContentType = "text/html";
                    await c.Response.WriteAsync("<body>one");
                    await c.Response.Body.FlushAsync();
                    await c.Response.WriteAsync("two</body>");
                    break;
                default: await next(c); break;
            }
        });
    }

    private static Task<DevToolsTestHost> Host(Action<BevelOptions>? o = null, string env = "Development") =>
        DevToolsTestHost.StartAsync(o, env, pipeline: Pages);

    private static int Count(string s, string needle) =>
        s.Split(needle).Length - 1;

    [Fact]
    public async Task Injects_before_body_close_with_src_and_api()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/multi", devToolsHeader: false);
        Assert.Equal(1, Count(r.Body, Tag));
        Assert.EndsWith("<script type=\"module\" src=\"/_bevel/assets/toolbar.js\" data-bevel-devtools data-api=\"/_bevel/api/v1\" data-live-reload=\"1\"></script></body>\n", r.Body);
        Assert.Contains("&lt;/body&gt; </body> tail</pre><", r.Body);
    }

    [Fact]
    public async Task Appends_when_no_body_close()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/nobody", devToolsHeader: false);
        Assert.StartsWith("<html><p>hi</p></html><script", r.Body);
        Assert.EndsWith("</script>", r.Body);
    }

    [Fact]
    public async Task Uppercase_body_close_is_matched()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/upper", devToolsHeader: false);
        Assert.Contains("x<script", r.Body);
        Assert.EndsWith("</BODY></HTML>", r.Body);
    }

    [Fact]
    public async Task Injects_404_but_not_500()
    {
        await using var host = await Host();
        Assert.Contains(Tag, (await host.SendAsync("/t/404", devToolsHeader: false)).Body);
        var r = await host.SendAsync("/t/500", devToolsHeader: false);
        Assert.DoesNotContain(Tag, r.Body);
        Assert.Equal(500, r.Status);
    }

    [Fact]
    public async Task Head_gzip_and_non_html_are_skipped()
    {
        await using var host = await Host();
        Assert.DoesNotContain(Tag, (await host.SendAsync("/t/multi", "HEAD", devToolsHeader: false)).Body);
        Assert.Equal("<body>z</body>", (await host.SendAsync("/t/gzip", devToolsHeader: false)).Body);
        Assert.Equal("{\"a\":1}", (await host.SendAsync("/t/json", devToolsHeader: false)).Body);
        Assert.DoesNotContain(Tag, (await host.SendAsync("/t/multi", devToolsHeader: false,
            tweak: c => c.Request.Headers.Range = "bytes=0-5")).Body);
    }

    [Fact]
    public async Task Content_length_is_updated()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/length", devToolsHeader: false);
        Assert.Contains(Tag, r.Body);
        Assert.Equal(Encoding.UTF8.GetByteCount(r.Body), r.Headers.ContentLength);
    }

    [Fact]
    public async Task Flushed_chunks_are_buffered_and_injected_once()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/chunks", devToolsHeader: false);
        Assert.StartsWith("<body>onetwo<script", r.Body);
        Assert.Equal(1, Count(r.Body, Tag));
    }

    [Fact]
    public async Task Over_eight_megabytes_passes_through()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/big", devToolsHeader: false);
        Assert.DoesNotContain(Tag, r.Body);
        Assert.Equal(ToolbarInjectionMiddleware.MaxBuffer + 10 + "<body></body>".Length, r.Body.Length);
    }

    [Fact]
    public async Task Nonce_from_items_is_html_encoded()
    {
        await using var host = await Host();
        var r = await host.SendAsync("/t/nonce", devToolsHeader: false);
        Assert.Contains("nonce=\"a&quot;b&lt;c&gt;&amp;\"", r.Body);
    }

    [Fact]
    public async Task Pathbase_and_custom_path_are_used()
    {
        await using var host = await Host(o => o.DevTools.Path = "/tools/dev");
        var r = await host.SendAsync("/t/multi", devToolsHeader: false, tweak: c => c.Request.PathBase = "/app");
        Assert.Contains("src=\"/app/tools/dev/assets/toolbar.js\" data-bevel-devtools data-api=\"/app/tools/dev/api/v1\"", r.Body);
    }

    [Fact]
    public async Task Toolbar_false_and_production_do_not_inject()
    {
        await using (var off = await Host(o => o.DevTools.Toolbar = false))
            Assert.DoesNotContain(Tag, (await off.SendAsync("/t/multi", devToolsHeader: false)).Body);
        await using (var prod = await Host(env: "Production"))
            Assert.DoesNotContain(Tag, (await prod.SendAsync("/t/multi", devToolsHeader: false)).Body);
    }

    [Fact]
    public async Task Remote_peer_and_bad_host_do_not_inject()
    {
        await using var host = await Host();
        Assert.DoesNotContain(Tag, (await host.SendAsync("/t/multi", ip: "203.0.113.5", devToolsHeader: false)).Body);
        Assert.DoesNotContain(Tag, (await host.SendAsync("/t/multi", host: "attacker.example", devToolsHeader: false)).Body);
        Assert.DoesNotContain(Tag, (await host.SendAsync("/t/multi", ip: null, devToolsHeader: false)).Body);
    }

    [Fact]
    public async Task Real_bevel_page_is_injected_and_dev_tools_pages_are_not()
    {
        await using var host = await Host();
        var home = await host.SendAsync("/", devToolsHeader: false);
        Assert.Equal(1, Count(home.Body, Tag));
        var page = await host.SendAsync("/_bevel", devToolsHeader: false);
        Assert.Equal(1, Count(page.Body, Tag)); // the page's own script tag (page mode), not a second injected one
        Assert.Contains("data-mode=\"page\"", page.Body);
    }
}
