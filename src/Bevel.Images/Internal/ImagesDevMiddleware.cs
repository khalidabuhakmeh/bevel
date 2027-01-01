using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

/// <summary>
///     Adds the live-variant middleware: never while exporting (<see cref="BevelExportRequestProvider" />). When effective
///     development mode is on (<see cref="BevelOptions.IsDevelopment" /> or <c>IHostEnvironment.IsDevelopment()</c>),
///     it runs outermost before <c>next(app)</c>. Otherwise (Production/Staging live fallback), it runs after
///     <c>next(app)</c> so authorization, static-file caching, and <c>wwwroot</c> exported files always run first.
/// </summary>
internal sealed class ImagesDevStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        var sp = app.ApplicationServices;
        if (sp.GetRequiredService<BevelExportRequestProvider>().Request.Enabled)
        {
            next(app);
            return;
        }

        var effectiveDev = sp.GetRequiredService<IOptions<BevelOptions>>().Value.IsDevelopment
                           ?? sp.GetRequiredService<IHostEnvironment>().IsDevelopment();
        if (effectiveDev)
        {
            app.UseMiddleware<ImagesDevMiddleware>();
            next(app);
        }
        else
        {
            next(app);
            app.UseMiddleware<ImagesDevMiddleware>();
        }
    };
}

/// <summary>
///     Serves variants that <c>&lt;BevelImage&gt;</c> registered in <see cref="DevVariantRegistry" />. The request path is
///     only a lookup key: the source, width and quality come from the registry entry, never from the URL, and nothing
///     on disk is touched for an unregistered path.
/// </summary>
internal sealed class ImagesDevMiddleware
{
    private readonly RequestDelegate _next;
    private readonly DevVariantRegistry _registry;
    private readonly ImageVariantCache _cache;
    private readonly ILogger<ImagesDevMiddleware> _logger;
    private readonly string _bevelBase; // "" or "/repo"
    private readonly bool _warnLiveServing;
    private readonly string _environmentName;
    private int _liveServingWarned;

    public ImagesDevMiddleware(RequestDelegate next, DevVariantRegistry registry, ImageVariantCache cache,
        IOptions<BevelOptions> bevel, IHostEnvironment environment, ILogger<ImagesDevMiddleware> logger)
    {
        _next = next;
        _registry = registry;
        _cache = cache;
        _logger = logger;
        _bevelBase = (bevel.Value.PathBase ?? "").TrimEnd('/');
        _warnLiveServing = !(bevel.Value.IsDevelopment ?? environment.IsDevelopment());
        _environmentName = environment.EnvironmentName;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        if (_registry.IsEmpty || !LooksLikeVariantRequest(request))
        {
            await _next(context);
            return;
        }

        var key = StripBase(request, _bevelBase);
        if (_registry.TryGet(key) is not { } variant ||
            !key.EndsWith(variant.Spec.Extension, StringComparison.Ordinal))
        {
            await _next(context); // not ours: static files, other middleware or a normal 404
            return;
        }

        ImageVariantResult result;
        try
        {
            result = await _cache.GetOrCreateAsync(variant.SourcePath, variant.Spec, context.RequestAborted)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = new ImageVariantResult(VariantOutcome.PassThrough, null, 0, 0, 0, null, false,
                PassThroughReason.Unreadable, ex.Message);
        }

        if (result is { Kept: true, Path: { } file } && result.Key == variant.CacheKey && File.Exists(file))
        {
            if (_warnLiveServing && Interlocked.Exchange(ref _liveServingWarned, 1) == 0)
            {
                _logger.LogWarning(
                    "Bevel.Images: serving live-rendered image variant '{Path}' from cache in {Environment} because no exported variant file exists in wwwroot. " +
                    "Run `dotnet run -- --bevel-build` before publishing (or set BevelExportOnPublish), or set ASPNETCORE_ENVIRONMENT=Development (or BevelOptions.IsDevelopment = true) for local development.",
                    key, _environmentName);
            }

            var length = new FileInfo(file).Length;
            context.Response.StatusCode = StatusCodes.Status200OK;
            context.Response.ContentType = variant.Spec.ContentType;
            context.Response.ContentLength = length;
            context.Response.Headers.CacheControl = "no-cache";
            if (HttpMethods.IsHead(request.Method)) return;
            await context.Response.SendFileAsync(file, context.RequestAborted);
            return;
        }

        if (result.Outcome == VariantOutcome.DroppedLarger || (result.Kept && result.Key != variant.CacheKey))
        {
            // Dropped (not smaller) or the source changed since render (stale hash): the page re-renders with a new URL.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // Encoding failed or the source is gone: BEVEL133 and fall back to the original, built from the registered source.
        _logger.LogWarning(Diagnostics.EventFor(Diagnostics.EncodeFailed), "{Message}", Diagnostics.FormatAs("warning",
            Diagnostics.EncodeFailed, $"Could not produce variant '{key}'; redirecting to the original image. {result.Message}"));
        // The target comes from the registry entry (the source URL the component resolved), never from the request.
        var links = context.RequestServices.GetService<ISiteLinks>();
        var target = links?.Asset(variant.SourceUrl) ?? variant.SourceUrl;
        // A path base such as "/\host" would make the target another origin: answer 404 like the other
        // "no variant to serve" path instead of redirecting.
        if (!BevelSafeUrl.IsLocal(target))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        context.Response.StatusCode = StatusCodes.Status302Found;
        context.Response.Headers.Location = target;
    }

    internal static bool LooksLikeVariantRequest(HttpRequest request)
    {
        var path = request.Path.Value ?? "";
        return (path.EndsWith(".webp", StringComparison.Ordinal) || path.EndsWith(".avif", StringComparison.Ordinal)) &&
               (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method));
    }

    /// <summary>Decoded path without PathBase and leading slash. Decoding happened once, in Kestrel.</summary>
    internal static string StripBase(HttpRequest request, string bevelBase)
    {
        var path = request.Path.Value ?? "";
        var reqBase = request.PathBase.Value ?? "";
        if (bevelBase.Length > 0)
        {
            // Either UsePathBase already moved the configured base to PathBase, or it is still in Path.
            if (!string.Equals(reqBase, bevelBase, StringComparison.OrdinalIgnoreCase))
            {
                var full = reqBase + path;
                if (!full.StartsWith(bevelBase + "/", StringComparison.OrdinalIgnoreCase)) return path.TrimStart('/');
                path = full[bevelBase.Length..];
            }
        }

        return path.TrimStart('/');
    }
}
