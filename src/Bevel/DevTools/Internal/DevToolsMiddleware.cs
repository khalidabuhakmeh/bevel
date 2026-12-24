using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     The outermost middleware of the dev tools. Requests outside <c>{PathBase}{Path}</c> pass through untouched.
///     Requests under it must come from an allowed peer (N1) with an allowed Host (R3), else they get a bare 404; then
///     only GET/HEAD are served (405 otherwise).
/// </summary>
internal sealed class DevToolsMiddleware(
    RequestDelegate next,
    IOptions<BevelOptions> options,
    IDevToolsPeer peer,
    DevToolsApi api,
    DevToolsRunner runner,
    BevelRazorRenderer renderer,
    BevelExportRequestProvider export,
    DevLiveReloadHub liveReload)
{
    private readonly string _devPath = options.Value.DevTools.Path;
    private readonly string _bevelBase = options.Value.PathBase;

    public Task InvokeAsync(HttpContext context)
    {
        if (DevToolsPaths.Resolve(context.Request, _bevelBase, _devPath) is not var (basePath, rest)) return next(context);
        return HandleAsync(context, rest, basePath);
    }

    private async Task HandleAsync(HttpContext context, string rest, string basePath)
    {
        var o = options.Value.DevTools;
        var response = context.Response;

        // Defence in depth (R1): export never reaches middleware, but if it did, or the peer is unknown, do not serve.
        if (export.Request.Enabled || !DevToolsGate.IsPeerAllowed(peer.GetRemoteAddress(context), o.AllowRemote) ||
            !DevToolsGate.IsHostAllowed(context.Request.Host, o.AllowRemote ? o.AllowedHosts : null))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        DevToolsGate.ApplySecurityHeaders(response, false);

        var isGet = HttpMethods.IsGet(context.Request.Method);
        var isHead = HttpMethods.IsHead(context.Request.Method);
        if (!isGet && !isHead)
        {
            response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            response.Headers.Allow = "GET, HEAD";
            return;
        }

        if (rest.StartsWith("/assets/", StringComparison.Ordinal))
        {
            // Cheap static reads of embedded files, so they are not counted against the request limit (D2).
            // Exact allowlist inside DevToolsAssets; the name never reaches the file system or the manifest directly.
            if (!await DevToolsAssets.TryServeAsync(context, rest["/assets/".Length..], isHead))
                response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        if (rest is "/live")
        {
            if (!o.LiveReload || !isGet)
            {
                response.StatusCode = o.LiveReload ? StatusCodes.Status405MethodNotAllowed : StatusCodes.Status404NotFound;
                return;
            }

            await HandleLiveSseAsync(context);
            return;
        }

        var isApi = api.IsApiPath(rest);
        // A cross-origin page cannot send a custom header without a preflight, and no preflight ever succeeds.
        if (isApi && context.Request.Headers["X-Bevel-DevTools"] != "1")
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // Page, routes view and API share one process-wide limit (D2); over it nothing runs.
        if (!runner.TryEnterRequest(out var lease))
        {
            response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            response.Headers.RetryAfter = "1";
            response.ContentLength = 0;
            return;
        }

        using (lease)
        {
            if (isApi)
            {
                await api.HandleAsync(context, rest, isHead);
                return;
            }

            if (rest is "" or "/")
            {
                await WritePageAsync(context, StatusCodes.Status200OK, await BuildSiteModelAsync(context, basePath), isHead);
                return;
            }

            if (rest is "/routes" or "/routes/")
            {
                await HandleRoutesAsync(context, basePath, isHead);
                return;
            }

            response.StatusCode = StatusCodes.Status404NotFound;
        }
    }

    private async Task HandleLiveSseAsync(HttpContext context)
    {
        var sub = liveReload.TrySubscribe();
        if (sub is null)
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            return;
        }

        var (id, reader) = sub.Value;
        var response = context.Response;
        response.StatusCode = StatusCodes.Status200OK;
        response.ContentType = "text/event-stream; charset=utf-8";
        response.Headers.CacheControl = "no-store";
        response.Headers["X-Accel-Buffering"] = "no";

        try
        {
            var hello = System.Text.Json.JsonSerializer.Serialize(new
            {
                type = "connected",
                error = liveReload.LastError is { } e ? new { e.Code, e.Message, e.File, e.Line } : null
            });
            await response.WriteAsync($"data: {hello}\n\n", context.RequestAborted);
            await response.Body.FlushAsync(context.RequestAborted);

            var ct = context.RequestAborted;
            Task<bool>? tickTask = null;
            using var keepalive = new PeriodicTimer(TimeSpan.FromSeconds(20));
            while (!ct.IsCancellationRequested)
            {
                var readTask = reader.WaitToReadAsync(ct).AsTask();
                tickTask ??= keepalive.WaitForNextTickAsync(ct).AsTask();
                var done = await Task.WhenAny(readTask, tickTask);
                if (done == readTask)
                {
                    if (!await readTask) break;
                    while (reader.TryRead(out var frame))
                        await response.WriteAsync(frame, ct);
                    await response.Body.FlushAsync(ct);
                }
                else
                {
                    if (!await tickTask) break;
                    tickTask = null;
                    await response.WriteAsync(": keepalive\n\n", ct);
                    await response.Body.FlushAsync(ct);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally
        {
            liveReload.Unsubscribe(id);
        }
    }

    private async Task<DevToolsPageModel> BuildSiteModelAsync(HttpContext context, string basePath)
    {
        var run = await runner.RunAsync(static p => ScopeOf(p) is DevToolsPanelScope.Site or DevToolsPanelScope.Both,
            null, context.Request.PathBase.Value, context.RequestAborted);
        return new DevToolsPageModel(DevToolsText.Safe(runner.EnvironmentName, 60), basePath,
            DevToolsPageModelBuilder.BuildLine(run.Panels), "Site", null, null, null,
            run.Panels.Select(DevToolsPageModelBuilder.View).ToList(), SiteRootOf(basePath));
    }

    /// <summary>The site's home URL: the dev tools base without the dev tools path (keeps PathBase), with a trailing slash.</summary>
    private string SiteRootOf(string basePath) =>
        (basePath.EndsWith(_devPath, StringComparison.OrdinalIgnoreCase) ? basePath[..^_devPath.Length] : "") + "/";

    private async Task HandleRoutesAsync(HttpContext context, string basePath, bool head)
    {
        var raw = context.Request.Query["path"].FirstOrDefault();
        var env = DevToolsText.Safe(runner.EnvironmentName, 60);
        var pathBase = context.Request.PathBase.Value;
        if (raw is null || DevToolsRouteMatcher.Normalize(raw, options.Value.PathBase, pathBase) is null)
        {
            await WritePageAsync(context, StatusCodes.Status400BadRequest,
                new DevToolsPageModel(env, basePath, null, "Invalid path", null,
                    "The path query parameter is missing or invalid.", null, [], SiteRootOf(basePath)), head);
            return;
        }

        var ct = context.RequestAborted;
        var run = await runner.RunAsync(static p => ScopeOf(p) is DevToolsPanelScope.Page or DevToolsPanelScope.Both,
            raw, pathBase, ct);
        var build = DevToolsPageModelBuilder.BuildLine(run.Panels);
        if (build is null)
            build = DevToolsPageModelBuilder.BuildLine(
                (await runner.RunAsync(static p => p.Id == "bevel.build", null, pathBase, ct)).Panels);
        var model = new DevToolsPageModel(env, basePath, build, run.Path ?? "Page", run.Path,
            run.RouteMatched ? null : "not a Bevel route", DevToolsPageModelBuilder.RouteBlock(run.Route),
            run.Panels.Select(DevToolsPageModelBuilder.View).ToList(), SiteRootOf(basePath));
        await WritePageAsync(context, StatusCodes.Status200OK, model, head);
    }

    private async Task WritePageAsync(HttpContext context, int status, DevToolsPageModel model, bool head)
    {
        var html = await renderer.RenderAsync<DevToolsPage>(new Dictionary<string, object?> { ["Data"] = model });
        var bytes = System.Text.Encoding.UTF8.GetBytes(html);
        var response = context.Response;
        DevToolsGate.ApplySecurityHeaders(response, true);
        response.StatusCode = status;
        response.ContentType = "text/html; charset=utf-8";
        response.ContentLength = bytes.Length;
        if (!head) await response.Body.WriteAsync(bytes, context.RequestAborted);
    }

    private static DevToolsPanelScope ScopeOf(IBevelDevToolsPanel p)
    {
        try
        {
            return p.Scope;
        }
        catch
        {
            return DevToolsPanelScope.Site;
        }
    }
}
