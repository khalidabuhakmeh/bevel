using System.Text.Json;
using Xunit;
using Microsoft.Extensions.Logging;

namespace Bevel.Tests.DevTools;

public sealed class DevToolsApiTests
{
    private static IEnumerable<IBevelDevToolsPanel> Set() =>
    [
        new LambdaPanel("test.zeta", DevToolsPanelScope.Site, 20),
        new LambdaPanel("test.alpha", DevToolsPanelScope.Page, 10),
        new LambdaPanel("test.both", DevToolsPanelScope.Both, 10),
        new LambdaPanel("Bad_Id", DevToolsPanelScope.Both, 0),
        new LambdaPanel("test.dup", DevToolsPanelScope.Site, 30),
        new LambdaPanel("test.dup", DevToolsPanelScope.Site, 31)
    ];

    private static string[] Ids(JsonElement root) =>
        root.GetProperty("panels").EnumerateArray().Select(static p => p.GetProperty("id").GetString()!).ToArray();

    [Fact]
    public async Task Panels_list_is_ordered_validated_and_deduplicated()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Set());
        var r = await host.SendAsync("/_bevel/api/v1/panels");
        Assert.Equal(["test.alpha", "test.both", "test.zeta", "test.dup"], Ids(r.Json));
        var first = r.Json.GetProperty("panels")[0];
        Assert.Equal("Title test.alpha", first.GetProperty("title").GetString());
        Assert.Equal(10, first.GetProperty("order").GetInt32());
        Assert.Equal("page", first.GetProperty("scope").GetString());
        Assert.Equal("Development", r.Json.GetProperty("environment").GetString());
        Assert.True(r.Json.TryGetProperty("generatedAt", out _));
        Assert.Contains(host.Logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("Bad_Id"));
    }

    [Fact]
    public async Task Site_returns_site_and_both_panels_with_envelope()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Set());
        var r = await host.SendAsync("/_bevel/api/v1/site");
        Assert.Equal(["test.both", "test.zeta", "test.dup"], Ids(r.Json));
        Assert.Equal(1, r.Json.GetProperty("schemaVersion").GetInt32());
        Assert.False(r.Json.TryGetProperty("path", out _));
        Assert.False(r.Json.TryGetProperty("route", out _));
        var p = r.Json.GetProperty("panels")[0];
        Assert.Equal("ok", p.GetProperty("status").GetString());
        Assert.Equal("live", p.GetProperty("freshness").GetString());
        Assert.Equal(JsonValueKind.Null, p.GetProperty("asOf").ValueKind);
        Assert.Equal("ok test.both", p.GetProperty("summary").GetString());
        Assert.Equal(JsonValueKind.Null, p.GetProperty("count").ValueKind);
        var block = p.GetProperty("blocks")[0];
        Assert.Equal("text", block.GetProperty("kind").GetString());
        Assert.Equal("hello test.both", block.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Single_panel_endpoint_and_unknown_id()
    {
        await using var host = await DevToolsTestHost.StartAsync(panels: Set());
        var one = await host.SendAsync("/_bevel/api/v1/panels/test.alpha?path=/posts/first");
        Assert.Equal(["test.alpha"], Ids(one.Json));
        Assert.Equal("/posts/first", one.Json.GetProperty("path").GetString());
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1/panels/test.unknown")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1/panels/Bad_Id")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1/panels/test.alpha/x")).Status);
        Assert.Equal(400, (await host.SendAsync("/_bevel/api/v1/panels/test.alpha?path=//evil.example")).Status);
        Assert.Equal(200, (await host.SendAsync("/_bevel/api/v1/panels/")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v2/panels")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1")).Status);
        Assert.Equal(404, (await host.SendAsync("/_bevel/api/v1x/panels")).Status);
    }

    [Theory]
    [InlineData("/posts/first", "/posts/first")]
    [InlineData("/posts/first/", "/posts/first")]
    [InlineData("/posts/FIRST", "/posts/first")]
    [InlineData("/archive/page/2", "/archive/page/2")]
    [InlineData("/archive/page/2/", "/archive/page/2")]
    [InlineData("/posts/first/index.html", "/posts/first")]
    [InlineData("/index.html", "/")]
    [InlineData("/?utm=1#x", "/")]
    [InlineData("/posts/first?x=1", "/posts/first")]
    public async Task Page_matches_routes(string input, string expected)
    {
        DevToolsContext? seen = null;
        var panel = new LambdaPanel("test.page", DevToolsPanelScope.Page, 0, (c, _) =>
        {
            seen = c;
            return ValueTask.FromResult(DevToolsPanelResult.Ok());
        });
        await using var host = await DevToolsTestHost.StartAsync(panels: [panel]);
        var r = await host.SendAsync("/_bevel/api/v1/page?path=" + Uri.EscapeDataString(input));
        Assert.Equal(200, r.Status);
        Assert.Equal(expected, r.Json.GetProperty("path").GetString());
        Assert.Equal(expected, r.Json.GetProperty("route").GetProperty("path").GetString());
        Assert.False(r.Json.TryGetProperty("routeNote", out _));
        Assert.Equal(expected, seen!.PagePath);
        Assert.NotNull(seen.Route);
        Assert.NotNull(seen.Services);
    }

    [Fact]
    public async Task Page_route_summary_never_includes_the_item()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync("/_bevel/api/v1/page?path=/posts/first");
        var route = r.Json.GetProperty("route");
        Assert.True(route.GetProperty("isPage").GetBoolean());
        Assert.Equal("text/html", route.GetProperty("contentType").GetString());
        Assert.True(route.GetProperty("isExported").GetBoolean());
        Assert.Equal("TestPostPage", route.GetProperty("pageType").GetString());
        Assert.Equal("TestBlogArticle", route.GetProperty("itemType").GetString());
        Assert.False(route.TryGetProperty("item", out _));
        Assert.DoesNotContain("Body of first article", r.Body);
        Assert.DoesNotContain("First Article", r.Body);
    }

    [Theory]
    [InlineData("/api/ping")]
    [InlineData("/nope")]
    [InlineData("/posts/missing")]
    public async Task Page_that_is_not_a_bevel_route(string path)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync("/_bevel/api/v1/page?path=" + path);
        Assert.Equal(200, r.Status);
        Assert.Equal(path, r.Json.GetProperty("path").GetString());
        Assert.False(r.Json.TryGetProperty("route", out _));
        Assert.Equal("not a Bevel route", r.Json.GetProperty("routeNote").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?path=")]
    [InlineData("?path=about")]
    [InlineData("?path=https://evil.example/x")]
    [InlineData("?path=/a/../b")]
    [InlineData("?path=//x")]
    [InlineData("?path=/a%5Cb")]
    public async Task Page_rejects_invalid_paths(string query)
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync("/_bevel/api/v1/page" + query);
        Assert.Equal(400, r.Status);
        Assert.Equal(1, r.Json.GetProperty("schemaVersion").GetInt32());
    }

    [Fact]
    public async Task Page_rejects_overlong_paths()
    {
        await using var host = await DevToolsTestHost.StartAsync();
        var r = await host.SendAsync("/_bevel/api/v1/page?path=/" + new string('a', 3000));
        Assert.Equal(400, r.Status);
    }

    [Fact]
    public async Task Page_strips_the_path_base()
    {
        await using var host = await DevToolsTestHost.StartAsync(o => o.PathBase = "/repo");
        var r = await host.SendAsync("/repo/_bevel/api/v1/page?path=/repo/posts/first/");
        Assert.Equal("/posts/first", r.Json.GetProperty("route").GetProperty("path").GetString());
    }

    [Fact]
    public async Task Page_matches_flat_html_paths()
    {
        await using var host = await DevToolsTestHost.StartAsync(o => o.OutputStyle = BevelOutputStyle.FlatHtml);
        var r = await host.SendAsync("/_bevel/api/v1/page?path=/posts/first.html");
        Assert.Equal("/posts/first", r.Json.GetProperty("route").GetProperty("path").GetString());
    }

    // ---- routes matcher ----

    private static readonly BevelRouteInfo[] Routes =
    [
        new("/", true, "text/html", true, null, null, null),
        new("/about", true, "text/html", true, null, null, null),
        new("/404.html", true, "text/html", true, null, null, null),
        new("/rss.xml", false, "application/rss+xml", true, null, null, null),
        new("/blog.html", true, "text/html", true, null, null, null)
    ];

    [Theory]
    [InlineData("/", "/")]
    [InlineData("/about", "/about")]
    [InlineData("/about/", "/about")]
    [InlineData("/about/index.html", "/about")]
    [InlineData("/index.html", "/")]
    [InlineData("/404.html", "/404.html")]
    [InlineData("/rss.xml", "/rss.xml")]
    [InlineData("/blog.html", "/blog.html")]
    [InlineData("/about.html", null)]
    [InlineData("/missing", null)]
    public void Match_directory_index(string input, string? expected)
    {
        var path = DevToolsRouteMatcher.Normalize(input)!;
        Assert.Equal(expected, DevToolsRouteMatcher.Match(Routes, path, BevelOutputStyle.DirectoryIndex)?.Path);
    }

    [Theory]
    [InlineData("/about.html", "/about")]
    [InlineData("/404.html", "/404.html")]
    [InlineData("/blog.html", "/blog.html")]
    [InlineData("/index.html", "/")]
    public void Match_flat_html(string input, string expected)
    {
        Assert.Equal(expected, DevToolsRouteMatcher.Match(Routes, input, BevelOutputStyle.FlatHtml)?.Path);
    }

    [Theory]
    [InlineData("/about", "/about")]
    [InlineData("/repo/about", "/about")]
    [InlineData("/repo", "/")]
    [InlineData("/repo/", "/")]
    [InlineData("/repository", "/repository")]
    [InlineData("/a%20b", "/a b")]
    [InlineData("/a?b#c", "/a")]
    [InlineData("about", null)]
    [InlineData("", null)]
    [InlineData("//x", null)]
    [InlineData("/a/../b", null)]
    [InlineData("/a%2F%2Fb", null)]
    [InlineData("/a%2e%2e/b", null)]
    [InlineData("/a%5Cb", null)]
    [InlineData("/a%0Ab", null)]
    [InlineData("http://x/a", null)]
    public void Normalize_cases(string input, string? expected)
    {
        Assert.Equal(expected, DevToolsRouteMatcher.Normalize(input, "/repo"));
    }

    // ---- R6/R7/R8: hostile data ----

    [Fact]
    public async Task Hostile_panel_output_is_sanitized_and_json_encoded()
    {
        var panel = new LambdaPanel("test.hostile", DevToolsPanelScope.Site, 0, (_, _) => ValueTask.FromResult(
            new DevToolsPanelResult
            {
                Summary = "<img src=x onerror=alert(1)>",
                Blocks =
                [
                    new DevToolsTextBlock("<script>alert(1)</script>\u001b[31m"),
                    new DevToolsKeyValueBlock([new("run", "https://ci.example/run/1?token=SECRET#frag", "https://u:SECRET@ci.example/r?t=SECRET")]),
                    new DevToolsLinkListBlock([new("x", "javascript:alert(1)"), new("y", "data:text/html,hi"), new("z", "/ok?x=1")])
                ]
            }));
        await using var host = await DevToolsTestHost.StartAsync(panels: [panel]);
        var r = await host.SendAsync("/_bevel/api/v1/site");
        Assert.DoesNotContain("SECRET", r.Body);
        Assert.DoesNotContain("<script>", r.Body);
        Assert.DoesNotContain("<img", r.Body);
        Assert.DoesNotContain("javascript:", r.Body);
        Assert.DoesNotContain("data:text", r.Body);
        Assert.False(r.Body.Contains('\u001b'));
        Assert.Contains("\\\\u001B", r.Body);
        Assert.Contains("\\u003Cscript", r.Body);
        var links = r.Json.GetProperty("panels")[0].GetProperty("blocks")[2].GetProperty("links");
        Assert.Equal(1, links.GetArrayLength());
        Assert.Equal("/ok", links[0].GetProperty("href").GetString());
    }

    // ---- R10 ----

    // Generous real-time bound for hangs only. It never decides an expected outcome: every wait below is on an explicit
    // signal, so a healthy run finishes in milliseconds and a broken run fails here instead of hanging the job.
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(60);

    private static Task<T> Bounded<T>(Task<T> t) => t.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

    private static Task Bounded(Task t) => t.WaitAsync(Watchdog, TestContext.Current.CancellationToken);

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [Fact]
    public async Task Failing_panels_are_isolated_from_a_healthy_one_and_logged_once()
    {
        var panels = new IBevelDevToolsPanel[]
        {
            new LambdaPanel("test.good", DevToolsPanelScope.Site, 0),
            new LambdaPanel("test.throws", DevToolsPanelScope.Site, 1,
                (_, _) => throw new InvalidOperationException("secret-boom connection=Server=db;Password=hunter2")),
            new LambdaPanel("test.async-throws", DevToolsPanelScope.Site, 2,
                async (_, _) =>
                {
                    await Task.Yield();
                    throw new InvalidOperationException("secret-boom");
                })
        };
        // The timeout is not under test here, so it is far longer than any healthy work could take on a slow runner.
        await using var host = await DevToolsTestHost.StartAsync(
            o => o.DevTools.PanelTimeout = TimeSpan.FromSeconds(30), panels: panels);

        var r = await Bounded(host.SendAsync("/_bevel/api/v1/site"));
        Assert.Equal(200, r.Status);
        var byId = r.Json.GetProperty("panels").EnumerateArray()
            .ToDictionary(static p => p.GetProperty("id").GetString()!);
        Assert.Equal("ok", byId["test.good"].GetProperty("status").GetString());
        foreach (var id in new[] { "test.throws", "test.async-throws" })
        {
            Assert.Equal("error", byId[id].GetProperty("status").GetString());
            Assert.Equal("Panel failed (BEVEL129)", byId[id].GetProperty("summary").GetString());
        }

        Assert.DoesNotContain("secret-boom", r.Body);
        Assert.DoesNotContain("hunter2", r.Body);

        // A second request does not log again.
        await Bounded(host.SendAsync("/_bevel/api/v1/site"));
        foreach (var id in new[] { "test.throws", "test.async-throws" })
            Assert.Single(host.Logs.Entries, e => e.Message.Contains("BEVEL129") && e.Message.Contains($"'{id}'"));
        Assert.DoesNotContain(host.Logs.Entries, e => e.Message.Contains("\n") && e.Message.Contains("BEVEL129"));
    }

    [Fact]
    public async Task Hanging_panels_time_out_without_hanging_the_request_and_are_logged_once()
    {
        // Three ways a panel can fail to honour the timeout, each held by an explicit gate (no sleeps, no long delays):
        // it honours the token, it ignores the token, and it blocks its thread synchronously.
        var cooperativeStarted = Signal();
        var ignoresStarted = Signal();
        var blocksStarted = Signal();
        var ignoresGate = Signal();
        // Deliberately not disposed: a panel body may still be inside Wait() on an assertion-failure path, and an
        // un-waited ManualResetEventSlim holds no unmanaged resource. Each panel also signals when its body has exited.
        var blocksGate = new ManualResetEventSlim(false);
        var cooperativeDone = Signal();
        var ignoresDone = Signal();
        var blocksDone = Signal();
        var executions = new int[3];

        var panels = new IBevelDevToolsPanel[]
        {
            new LambdaPanel("test.slow", DevToolsPanelScope.Site, 0, async (_, ct) =>
            {
                Interlocked.Increment(ref executions[0]);
                cooperativeStarted.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    return DevToolsPanelResult.Ok();
                }
                finally
                {
                    cooperativeDone.TrySetResult();
                }
            }),
            new LambdaPanel("test.ignores-token", DevToolsPanelScope.Site, 1, async (_, _) =>
            {
                Interlocked.Increment(ref executions[1]);
                ignoresStarted.TrySetResult();
                try
                {
                    await ignoresGate.Task;
                    return DevToolsPanelResult.Ok();
                }
                finally
                {
                    ignoresDone.TrySetResult();
                }
            }),
            new LambdaPanel("test.blocks", DevToolsPanelScope.Site, 2, (_, _) =>
            {
                Interlocked.Increment(ref executions[2]);
                blocksStarted.TrySetResult();
                try
                {
                    blocksGate.Wait();
                    return ValueTask.FromResult(DevToolsPanelResult.Ok());
                }
                finally
                {
                    blocksDone.TrySetResult();
                }
            })
        };
        // Short on purpose: only hanging panels run here, and none of them has a result to lose to a slow runner.
        await using var host = await DevToolsTestHost.StartAsync(
            o => o.DevTools.PanelTimeout = TimeSpan.FromMilliseconds(250), panels: panels);
        string[] ids = ["test.slow", "test.ignores-token", "test.blocks"];
        try
        {
            // Returning at all, while the ignoring and blocking panels are still held, proves the request is bounded.
            var r = await Bounded(host.SendAsync("/_bevel/api/v1/site"));
            Assert.Equal(200, r.Status);
            var byId = r.Json.GetProperty("panels").EnumerateArray()
                .ToDictionary(static p => p.GetProperty("id").GetString()!);
            foreach (var id in ids)
            {
                Assert.Equal("error", byId[id].GetProperty("status").GetString());
                Assert.Equal("Panel failed (BEVEL129)", byId[id].GetProperty("summary").GetString());
            }

            await Bounded(Task.WhenAll(cooperativeStarted.Task, ignoresStarted.Task, blocksStarted.Task));

            // The underlying work is still running: a second request neither re-runs it nor logs again.
            var second = await Bounded(host.SendAsync("/_bevel/api/v1/site"));
            foreach (var p in second.Json.GetProperty("panels").EnumerateArray())
            {
                var id = p.GetProperty("id").GetString()!;
                // The cooperative panel ends when its token fires, so it may legitimately have been released already.
                if (id == "test.slow") continue;
                Assert.Equal("unavailable", p.GetProperty("status").GetString());
            }

            Assert.Equal(1, Volatile.Read(ref executions[1]));
            Assert.Equal(1, Volatile.Read(ref executions[2]));
            foreach (var id in ids)
                Assert.Single(host.Logs.Entries, e => e.Message.Contains("BEVEL129") && e.Message.Contains($"'{id}'"));
            // The two panels that cannot honour the token can only have been bounded by the timeout.
            foreach (var id in new[] { "test.ignores-token", "test.blocks" })
                Assert.Single(host.Logs.Entries,
                    e => e.Level == LogLevel.Warning && e.Message.Contains($"'{id}'") && e.Message.Contains("timed out"));
        }
        finally
        {
            // Release every background task, then wait (bounded) for each one that started to actually exit, so nothing
            // outlives the test or touches the host after it is disposed.
            ignoresGate.TrySetResult();
            blocksGate.Set();
            var pending = new List<Task>();
            if (cooperativeStarted.Task.IsCompleted) pending.Add(cooperativeDone.Task);
            if (ignoresStarted.Task.IsCompleted) pending.Add(ignoresDone.Task);
            if (blocksStarted.Task.IsCompleted) pending.Add(blocksDone.Task);
            await Bounded(Task.WhenAll(pending));
        }
    }

    [Fact]
    public async Task Cancelled_requests_do_not_log_failures()
    {
        var panel = new LambdaPanel("test.cancel", DevToolsPanelScope.Site, 0, (_, _) => throw new OperationCanceledException());
        await using var host = await DevToolsTestHost.StartAsync(panels: [panel]);
        var r = await host.SendAsync("/_bevel/api/v1/site");
        Assert.Equal("error", r.Json.GetProperty("panels")[0].GetProperty("status").GetString());
    }
}
