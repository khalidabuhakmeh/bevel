using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>JSON API v1 of the dev tools: <c>panels</c>, <c>panels/{id}</c>, <c>page</c>, <c>site</c>.</summary>
internal sealed class DevToolsApi(DevToolsRunner runner, IOptions<BevelOptions> options)
{
    private const string Prefix = "/api/v1";

    public bool IsApiPath(string rest)
    {
        return rest.Equals("/api", StringComparison.OrdinalIgnoreCase) ||
               rest.StartsWith("/api/", StringComparison.OrdinalIgnoreCase);
    }

    public async Task HandleAsync(HttpContext context, string rest, bool head)
    {
        var ct = context.RequestAborted;
        var route = rest.Length > 1 ? rest.TrimEnd('/') : rest;
        if (!route.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ||
            (route.Length > Prefix.Length && route[Prefix.Length] != '/'))
        {
            await NotFound(context);
            return;
        }

        var tail = route[Prefix.Length..].Trim('/');
        var path = context.Request.Query["path"].FirstOrDefault();
        var pathBase = context.Request.PathBase.Value;
        try
        {
            if (tail == "panels")
            {
                var list = runner.ListPanels().Select(static p => Describe(p)).ToList();
                await WriteAsync(context, 200,
                    new DevToolsPanelListEnvelope(DevToolsJson.SchemaVersion, DateTimeOffset.UtcNow, Env(), list), head);
            }
            else if (tail.StartsWith("panels/", StringComparison.Ordinal))
            {
                var id = tail["panels/".Length..];
                if (!DevToolsPanelId.IsValid(id) || id.Contains('/'))
                {
                    await NotFound(context);
                    return;
                }

                if (path is not null && DevToolsRouteMatcher.Normalize(path, options.Value.PathBase, pathBase) is null)
                {
                    await BadRequest(context, head);
                    return;
                }

                var run = await runner.RunAsync(p => p.Id == id, path, pathBase, ct);
                if (run.Panels.Count == 0)
                {
                    await NotFound(context);
                    return;
                }

                await WriteAsync(context, 200, Envelope(run, path is not null), head);
            }
            else if (tail == "page")
            {
                if (path is null || DevToolsRouteMatcher.Normalize(path, options.Value.PathBase, pathBase) is null)
                {
                    await BadRequest(context, head);
                    return;
                }

                var run = await runner.RunAsync(p => ScopeOf(p) is DevToolsPanelScope.Page or DevToolsPanelScope.Both,
                    path, pathBase, ct);
                await WriteAsync(context, 200, Envelope(run, true), head);
            }
            else if (tail == "site")
            {
                var run = await runner.RunAsync(p => ScopeOf(p) is DevToolsPanelScope.Site or DevToolsPanelScope.Both,
                    null, pathBase, ct);
                await WriteAsync(context, 200, Envelope(run, false), head);
            }
            else
            {
                await NotFound(context);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Client went away.
        }
    }

    private string Env()
    {
        return DevToolsText.Safe(runner.EnvironmentName, 60);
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

    private static DevToolsPanelListItem Describe(IBevelDevToolsPanel p)
    {
        string title;
        int order;
        try
        {
            title = DevToolsText.Safe(p.Title, 120);
            order = p.Order;
        }
        catch
        {
            title = p.Id;
            order = int.MaxValue;
        }

        return new DevToolsPanelListItem(p.Id, title, order, ScopeOf(p));
    }

    private DevToolsEnvelope Envelope(DevToolsRun run, bool pathRequested)
    {
        var entries = run.Panels.Select(static r =>
        {
            var d = Describe(r.Panel);
            return new DevToolsPanelEntry(d.Id, d.Title, d.Order, d.Scope, r.Result.Status, r.Result.Freshness,
                r.Result.AsOf, r.Result.Summary, r.Result.Count, r.Result.Blocks);
        }).ToList();
        IReadOnlyList<DevToolsActionEntry>? actions = null;
        if (pathRequested)
        {
            var list = runner.ListActions();
            if (list.Count > 0) actions = list;
        }
        return new DevToolsEnvelope(DevToolsJson.SchemaVersion, DateTimeOffset.UtcNow, Env(),
            pathRequested ? run.Path : null, run.Route,
            pathRequested && !run.RouteMatched ? "not a Bevel route" : null, entries, actions);
    }

    private static Task NotFound(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return Task.CompletedTask;
    }

    private static Task BadRequest(HttpContext context, bool head)
    {
        return WriteAsync(context, 400, new DevToolsErrorEnvelope(DevToolsJson.SchemaVersion, "invalid path"), head);
    }

    private static async Task WriteAsync<T>(HttpContext context, int status, T body, bool head)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(body, DevToolsJson.Options);
        var response = context.Response;
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength = bytes.Length;
        if (head) return;
        await response.Body.WriteAsync(bytes, context.RequestAborted);
    }
}
