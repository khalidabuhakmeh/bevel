using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Strop.Tests.Components;
using Xunit;

namespace Strop.Tests;

/// <summary>
///     Status-code pages and exception handler re-execution with Strop pages: the original status is preserved and
///     the body is written.
/// </summary>
public sealed class StatusCodePageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"strop-status-{Guid.NewGuid():N}");

    public StatusCodePageTests()
    {
        Directory.CreateDirectory(Www);
    }

    private string Www => Path.Combine(_root, "wwwroot");

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    private WebApplication Build(string env, bool? isDevelopment, Action<WebApplication> pipeline)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = env });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<TestArticleStore>();
        builder.Services.AddStrop(o =>
        {
            o.ExportOnStart = false;
            o.IsDevelopment = isDevelopment;
        });
        var app = builder.Build();
        pipeline(app);
        app.UseStaticFiles();
        app.MapStatic<TestNotFoundPage>("/404.html");
        app.MapStatic<TestErrorPage>("/error");
        app.MapStatic<TestHomePage>("/");
        app.MapGet("/boom", (Func<string>)(() => throw new InvalidOperationException("boom")));
        return app;
    }

    /// <summary>Development renders live; Production serves previously exported files (exported here first).</summary>
    private async Task<WebApplication> Start(string env, Action<WebApplication> pipeline)
    {
        if (env == "Production")
        {
            await using var seed = Build("Development", true, pipeline);
            await seed.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        var app = Build(env, null, pipeline);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static void StatusPages(WebApplication app)
    {
        app.UseStatusCodePagesWithReExecute("/404.html");
    }

    private static void ErrorHandler(WebApplication app)
    {
        app.UseExceptionHandler("/error");
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task UnknownUrl_Returns404_WithTheStyledPageBody(string env)
    {
        await using var app = await Start(env, StatusPages);
        var resp = await app.GetTestClient().GetAsync("/nope", TestContext.Current.CancellationToken);
        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode); // not a soft 404
        Assert.Contains("NOT-FOUND-MARKER", body);
        Assert.StartsWith("<!DOCTYPE html>", body);
        Assert.Null(resp.Headers.ETag); // a re-executed response is for another URL: no validators
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Production_ReexecutedResponse_IsNeverA304()
    {
        await using var app = await Start("Production", StatusPages);
        var client = app.GetTestClient();
        var direct = await client.GetAsync("/404.html", TestContext.Current.CancellationToken);
        var etag = direct.Headers.ETag!.ToString();

        var request = new HttpRequestMessage(HttpMethod.Get, "/nope");
        request.Headers.TryAddWithoutValidation("If-None-Match", etag);
        var resp = await client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("NOT-FOUND-MARKER",
            await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task DirectRequest_KeepsItsNormalStatus(string env)
    {
        await using var app = await Start(env, StatusPages);
        var resp = await app.GetTestClient().GetAsync("/404.html", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("NOT-FOUND-MARKER",
            await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(env == "Production", resp.Headers.ETag is not null); // exported file vs live render
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task Head_OnUnknownUrl_Is404_WithoutBody(string env)
    {
        await using var app = await Start(env, StatusPages);
        var resp = await app.GetTestClient().SendAsync(new HttpRequestMessage(HttpMethod.Head, "/nope"),
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Empty(await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task ExceptionHandler_Reexecution_Keeps500_AndWritesBody(string env)
    {
        await using var app = await Start(env, ErrorHandler);
        var resp = await app.GetTestClient().GetAsync("/boom", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.InternalServerError, resp.StatusCode);
        Assert.Contains("ERROR-MARKER", await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task OtherStropResults_AlsoKeepTheReexecutedStatus()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            { ContentRootPath = _root, WebRootPath = Www, EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddStrop(o => o.ExportOnStart = false);
        await using var app = builder.Build();
        app.UseStatusCodePagesWithReExecute("/404.json");
        app.MapStatic("/404.json", () => StropResults.Json(new { error = "not found" }));
        await app.StartAsync(TestContext.Current.CancellationToken);
        var resp = await app.GetTestClient().GetAsync("/nope", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Contains("not found", await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        await app.StopAsync(TestContext.Current.CancellationToken);
    }
}
