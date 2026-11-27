using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Strop.Tests.Components;
using Xunit;

namespace Strop.Tests;

/// <summary>StropResults parity with Results.Content / Results.Json: charset, Content-Length, GET/HEAD.</summary>
public sealed class ContentResultTests : IDisposable
{
    private const string Text = "café ñandú — ünï";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"strop-content-{Guid.NewGuid():N}");

    public ContentResultTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string env, Action<WebApplication> map, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        services?.Invoke(builder.Services);
        builder.Services.AddStrop(o => o.ExportOnStart = false);
        var app = builder.Build();
        map(app);
        return app;
    }

    private static void MapContent(WebApplication app)
    {
        app.MapStatic("/html", () => StropResults.Html($"<p>{Text}</p>"));
        app.MapStatic("/xml", () => StropResults.Xml($"<a>{Text}</a>"));
        app.MapStatic("/text", () => StropResults.Text(Text));
        app.MapStatic("/latin1", () => StropResults.Text(Text, "text/plain; charset=iso-8859-1"));
        app.MapStatic("/win1252", () => StropResults.Text(Text, "text/plain; charset=windows-1252"));
        app.MapStatic("/unknown", () => StropResults.Text(Text, "text/plain; charset=x-no-such-charset"));
        app.MapStatic("/nocharset", () => StropResults.Text(Text, "text/csv"));
        app.MapStatic("/json", () => StropResults.Json(new { FirstName = Text }));
        app.MapStatic<TestHomePage>("/page");
    }

    private static async Task<(HttpResponseMessage Response, byte[] Body)> Send(HttpClient client, string url,
        HttpMethod method)
    {
        var response =
            await client.SendAsync(new HttpRequestMessage(method, url), TestContext.Current.CancellationToken);
        return (response, await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeclaredCharset_IsUsedForEncoding_AndHeaderStaysConsistent()
    {
        await using var app = Build("Development", MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var latin1 = await Send(client, "/latin1", HttpMethod.Get);
        Assert.Equal(Encoding.Latin1.GetBytes(Text), latin1.Body);
        Assert.NotEqual(Encoding.UTF8.GetBytes(Text), latin1.Body);
        Assert.Equal("text/plain; charset=iso-8859-1", latin1.Response.Content.Headers.ContentType?.ToString());
        Assert.Equal(latin1.Body.Length, latin1.Response.Content.Headers.ContentLength);

        var win = await Send(client, "/win1252", HttpMethod.Get);
        Assert.Equal(Encoding.GetEncoding("windows-1252").GetBytes(Text), win.Body);

        var unknown = await Send(client, "/unknown", HttpMethod.Get);
        Assert.Equal(Encoding.UTF8.GetBytes(Text), unknown.Body); // unknown charset: UTF-8, and the header says so
        Assert.Equal("utf-8", unknown.Response.Content.Headers.ContentType?.CharSet);

        var none = await Send(client, "/nocharset", HttpMethod.Get);
        Assert.Equal(Encoding.UTF8.GetBytes(Text), none.Body);
        Assert.Equal("text/csv; charset=utf-8", none.Response.Content.Headers.ContentType?.ToString());

        var utf8 = await Send(client, "/text", HttpMethod.Get);
        Assert.Equal(Encoding.UTF8.GetBytes(Text), utf8.Body); // no BOM
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/html")]
    [InlineData("/xml")]
    [InlineData("/text")]
    [InlineData("/latin1")]
    [InlineData("/json")]
    [InlineData("/page")]
    public async Task Get_AndHead_ReportTheSameLengthAndType_HeadHasNoBody(string url)
    {
        await using var app = Build("Development", MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var get = await Send(client, url, HttpMethod.Get);
        var head = await Send(client, url, HttpMethod.Head);
        Assert.Equal(HttpStatusCode.OK, head.Response.StatusCode);
        Assert.Empty(head.Body);
        Assert.Equal(get.Body.Length, get.Response.Content.Headers.ContentLength);
        Assert.Equal(get.Response.Content.Headers.ContentLength, head.Response.Content.Headers.ContentLength);
        Assert.Equal(get.Response.Content.Headers.ContentType?.ToString(),
            head.Response.Content.Headers.ContentType?.ToString());
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Json_UsesDiJsonOptions_LikeResultsJson()
    {
        await using var app = Build("Development", MapContent, s =>
            s.ConfigureHttpJsonOptions(o =>
                o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower));
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (resp, body) = await Send(app.GetTestClient(), "/json", HttpMethod.Get);
        Assert.Equal("application/json; charset=utf-8", resp.Content.Headers.ContentType?.ToString());
        Assert.Equal("{\"first_name\":\"" + Text + "\"}", Encoding.UTF8.GetString(body));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Json_DefaultsToWebOptions_WhenNoneConfigured()
    {
        await using var app = Build("Development", MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (_, body) = await Send(app.GetTestClient(), "/json", HttpMethod.Get);
        Assert.StartsWith("{\"firstName\":", Encoding.UTF8.GetString(body));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("/page")]
    [InlineData("/text")]
    [InlineData("/json")]
    public async Task ExportedFileServing_GetAndHead_Parity(string url)
    {
        await using (var seed = Build("Development", MapContent))
        {
            await seed.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        await using var app = Build("Production", MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var client = app.GetTestClient();

        var get = await Send(client, url, HttpMethod.Get);
        var head = await Send(client, url, HttpMethod.Head);
        Assert.Equal(url == "/page",
            get.Response.Headers
                .ETag is not null); // pages are served from the exported file; custom handlers always run live
        Assert.Equal(get.Body.Length, get.Response.Content.Headers.ContentLength);
        Assert.Equal(get.Response.Content.Headers.ContentLength, head.Response.Content.Headers.ContentLength);
        Assert.Equal(get.Response.Content.Headers.ContentType?.ToString(),
            head.Response.Content.Headers.ContentType?.ToString());
        Assert.Equal(get.Response.Headers.ETag, head.Response.Headers.ETag);
        Assert.Empty(head.Body);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ExportedNonUtf8Text_IsServedWithTheSameBytesAndCharset()
    {
        await using (var seed = Build("Development", MapContent))
        {
            await seed.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal(Encoding.Latin1.GetBytes(Text), File.ReadAllBytes(Path.Combine(Www, "latin1", "index.html")));

        await using var app = Build("Production", MapContent);
        await app.StartAsync(TestContext.Current.CancellationToken);
        var (resp, body) = await Send(app.GetTestClient(), "/latin1", HttpMethod.Get);
        Assert.Equal(Encoding.Latin1.GetBytes(Text), body);
        Assert.Equal("text/plain; charset=iso-8859-1", resp.Content.Headers.ContentType?.ToString());
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
