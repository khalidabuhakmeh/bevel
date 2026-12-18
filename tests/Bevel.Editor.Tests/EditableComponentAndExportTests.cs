using System.Net;
using System.Text;
using System.Text.Json;
using Bevel.Editor.Internal;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bevel.Editor.Tests;

public sealed record TestQuote(string Text);

public sealed record TestSiteData(IReadOnlyList<TestQuote> Quotes);

internal sealed class EditorTestHost : IAsyncDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-ed-host-{Guid.NewGuid():N}");
    private WebApplication _app = null!;

    public string Root => _root;
    public IServiceProvider Services => _app.Services;
    public TestSiteData Data { get; private set; } = null!;

    public static async Task<EditorTestHost> StartAsync(
        string environment = "Development",
        Action<BevelOptions>? configureBevel = null,
        Action<BevelEditorOptions>? configureEditor = null)
    {
        var host = new EditorTestHost();
        Directory.CreateDirectory(Path.Combine(host._root, "Data"));
        Directory.CreateDirectory(Path.Combine(host._root, "wwwroot"));

        await File.WriteAllTextAsync(Path.Combine(host._root, "Data", "quotes.yml"),
            "- text: First quote\n- text: Second quote\n", new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(host._root, "Data", "config.json"),
            "{\n  \"title\": \"Hello\"\n}\n", new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(host._root, "Data", "post.md"),
            "---\ntitle: Hello\n---\nBody text\n", new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(host._root, "Data", "notes.xml"),
            "<notes>\n  <note>One</note>\n</notes>\n", new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(host._root, "Data", "unlisted.yml"),
            "secret: true\n", new UTF8Encoding(false));
        await File.WriteAllTextAsync(Path.Combine(host._root, "appsettings.json"),
            "{ \"Secret\": \"nope\" }", new UTF8Encoding(false));

        host.Data = new TestSiteData([new TestQuote("First quote"), new TestQuote("Second quote")]);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = host._root,
            WebRootPath = Path.Combine(host._root, "wwwroot"),
            EnvironmentName = environment
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();

        builder.Services.AddSingleton(host.Data);
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = environment == "Development";
            configureBevel?.Invoke(o);
        });
        builder.Services.AddBevelEditor(configureEditor);

        var app = builder.Build();

        // Seed provenance for our test dataset & files
        var store = app.Services.GetRequiredService<EditorProvenanceStore>();
        store.SeedForTesting(new BevelProvenanceSnapshot(1,
        [
            new BevelDatasetProvenance(
                "Quotes", "yaml", "Data/quotes.yml", ["Data/quotes.yml"],
                Items:
                [
                    new BevelSourceSpan("Data/quotes.yml", 1, 1),
                    new BevelSourceSpan("Data/quotes.yml", 2, 2)
                ]),
            new BevelDatasetProvenance("Config", "json", "Data/config.json", ["Data/config.json"], new BevelSourceSpan("Data/config.json", 1, 3)),
            new BevelDatasetProvenance("Post", "markdown", "Data/post.md", ["Data/post.md"], new BevelSourceSpan("Data/post.md", 1, 4)),
            new BevelDatasetProvenance("Notes", "xml", "Data/notes.xml", ["Data/notes.xml"], new BevelSourceSpan("Data/notes.xml", 1, 3))
        ]), host.Data);

        app.MapStatic<TestPage>("/");
        await app.StartAsync();
        host._app = app;
        return host;
    }

    public async Task<(int Status, IHeaderDictionary Headers, string Body)> SendAsync(
        string method,
        string path,
        string? jsonBody = null,
        string? hostHeader = "localhost",
        IPAddress? remoteIp = null,
        bool withDevHeader = true,
        string? origin = null,
        string? fetchSite = null)
    {
        var server = _app.GetTestServer();
        var ctx = await server.SendAsync(c =>
        {
            c.Connection.RemoteIpAddress = remoteIp ?? IPAddress.Loopback;
            c.Request.Scheme = "http";
            c.Request.Method = method;
            if (hostHeader is not null) c.Request.Host = new HostString(hostHeader);

            var q = path.IndexOf('?');
            if (q >= 0)
            {
                c.Request.Path = path[..q];
                c.Request.QueryString = new QueryString(path[q..]);
            }
            else
            {
                c.Request.Path = path;
            }

            if (withDevHeader) c.Request.Headers["X-Bevel-DevTools"] = "1";
            if (origin is not null) c.Request.Headers.Origin = origin;
            if (fetchSite is not null) c.Request.Headers["Sec-Fetch-Site"] = fetchSite;
            if (jsonBody is not null)
            {
                var bytes = Encoding.UTF8.GetBytes(jsonBody);
                c.Request.ContentType = "application/json";
                c.Request.ContentLength = bytes.Length;
                c.Request.Body = new MemoryStream(bytes);
            }
        });

        using var reader = new StreamReader(ctx.Response.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync();
        return (ctx.Response.StatusCode, ctx.Response.Headers, body);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}

public sealed class EditableComponentAndExportTests
{
    [Fact]
    public async Task Development_loopback_request_emits_nested_comment_markers_manifest_and_script()
    {
        await using var host = await EditorTestHost.StartAsync();

        var (status, _, html) = await host.SendAsync("GET", "/", withDevHeader: false);

        Assert.Equal(200, status);
        // Outer list region + two inner quote regions
        Assert.Contains("<!--bevel:edit:start:1-->", html);
        Assert.Contains("<!--bevel:edit:end:1-->", html);
        Assert.Contains("<!--bevel:edit:start:2-->", html);
        Assert.Contains("<!--bevel:edit:end:2-->", html);
        Assert.Contains("<!--bevel:edit:start:3-->", html);
        Assert.Contains("<!--bevel:edit:end:3-->", html);
        // Zero wrapper elements around <blockquote>
        Assert.Contains("<blockquote class=\"quote\">First quote</blockquote>", html);
        // Manifest and module script injected
        Assert.Contains("id=\"__bevel-editor-regions\"", html);
        Assert.Contains("/_bevel-editor/assets/editor.js", html);
        Assert.Contains("Data/quotes.yml", html);
        // Never leaks absolute OS root path into the HTML
        Assert.DoesNotContain(host.Root, html);

        // DevTools /page API advertises the Edit action
        var (apiStatus, _, apiBody) = await host.SendAsync("GET", "/_bevel/api/v1/page?path=/");
        Assert.Equal(200, apiStatus);
        using var doc = JsonDocument.Parse(apiBody);
        var actions = doc.RootElement.GetProperty("actions");
        Assert.Equal(1, actions.GetArrayLength());
        Assert.Equal("editor.toggle", actions[0].GetProperty("id").GetString());
        Assert.Equal("Edit", actions[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Production_emits_zero_comments_zero_scripts_and_404_on_editor_endpoints()
    {
        await using var host = await EditorTestHost.StartAsync(environment: "Production");

        var (status, _, html) = await host.SendAsync("GET", "/", withDevHeader: false);
        Assert.Equal(200, status);
        Assert.DoesNotContain("bevel:edit", html);
        Assert.DoesNotContain("__bevel-editor-regions", html);
        Assert.DoesNotContain("editor.js", html);
        Assert.Contains("<blockquote class=\"quote\">First quote</blockquote>", html);

        var (apiStatus, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/ping");
        Assert.Equal(404, apiStatus);
    }

    [Fact]
    public async Task Static_export_emits_zero_comments_and_zero_editor_scripts()
    {
        var exportDir = Path.Combine(Path.GetTempPath(), $"bevel-ed-export-{Guid.NewGuid():N}");
        try
        {
            await using var host = await EditorTestHost.StartAsync(
                environment: "Development",
                configureBevel: o => o.OutputPath = exportDir);

            var exporter = host.Services.GetRequiredService<BevelStaticExporter>();
            await exporter.ExportAsync(exportDir);

            var exportedHtml = await File.ReadAllTextAsync(Path.Combine(exportDir, "index.html"));
            Assert.Contains("<blockquote class=\"quote\">First quote</blockquote>", exportedHtml);
            Assert.DoesNotContain("bevel:edit", exportedHtml);
            Assert.DoesNotContain("__bevel-editor-regions", exportedHtml);
            Assert.DoesNotContain("editor.js", exportedHtml);
        }
        finally
        {
            if (Directory.Exists(exportDir)) Directory.Delete(exportDir, true);
        }
    }
}
