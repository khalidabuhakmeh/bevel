using System.Text;
using Bevel.Minify.Internal;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.Minify;

/// <summary>Results that minify a string or file(s) and write it with correct headers; use inside <c>MapStatic</c> handlers.</summary>
public static class BevelMinifyResults
{
    /// <summary>Minified CSS from a string.</summary>
    public static IResult Css(string css, bool? minify = null, int statusCode = StatusCodes.Status200OK) =>
        Minified(css, BevelMinifyFormat.Css, minify, statusCode);

    /// <summary>Minified JavaScript from a string.</summary>
    public static IResult Js(string js, bool? minify = null, int statusCode = StatusCodes.Status200OK) =>
        Minified(js, BevelMinifyFormat.JavaScript, minify, statusCode);

    /// <summary>Minified HTML from a string (HTML link rewriting is applied first).</summary>
    public static IResult Html(string html, bool? minify = null, int statusCode = StatusCodes.Status200OK) =>
        Minified(html, BevelMinifyFormat.Html, minify, statusCode);

    /// <summary>Minified content of the given format from a string.</summary>
    public static IResult Minified(string content, BevelMinifyFormat format, bool? minify = null,
        int statusCode = StatusCodes.Status200OK)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new StringResult(content, format, minify, statusCode);
    }

    /// <summary>A minified file under the content root; the format comes from its extension.</summary>
    /// <exception cref="BevelMinifyException">BEVEL147 when the extension is not supported.</exception>
    public static IResult File(string path, Action<BevelMinifyFileOptions>? configure = null,
        int statusCode = StatusCodes.Status200OK)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var format = Detect(path);
        return new FileResult(format, [path], Configure(configure), statusCode);
    }

    /// <summary>An ordered bundle of files (CSS joined with newline, JavaScript with <c>;\n</c>).</summary>
    public static IResult Files(BevelMinifyFormat format, IReadOnlyList<string> paths,
        Action<BevelMinifyFileOptions>? configure = null, int statusCode = StatusCodes.Status200OK)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0) throw new ArgumentException("At least one path is required.", nameof(paths));
        if (format == BevelMinifyFormat.Html && paths.Count > 1)
            throw new ArgumentException("HTML cannot be bundled; pass a single path.", nameof(paths));
        return new FileResult(format, paths, Configure(configure), statusCode);
    }

    internal static BevelMinifyFormat Detect(string path)
    {
        if (MinifyFormats.TryDetect(path, out var format, out _)) return format;
        throw new BevelMinifyException(Diagnostics.UnsupportedExtension,
            $"'{path}' has an unsupported extension. Supported: .css, .js, .mjs, .html, .htm.");
    }

    internal static BevelMinifyFileOptions Configure(Action<BevelMinifyFileOptions>? configure)
    {
        var o = new BevelMinifyFileOptions();
        configure?.Invoke(o);
        return o;
    }

    internal static IResult Serve(string identity, BevelMinifyFormat format, IReadOnlyList<MinifySource> sources,
        BevelMinifyFileOptions options, int statusCode) =>
        new FileResult(format, sources.Select(static s => s.FullPath).ToList(), options, statusCode, identity, sources);

    private static async Task Write(HttpContext http, byte[] body, string contentType, int statusCode, string? etag)
    {
        http.Items[MinifyConstants.DoneItemKey] = true;
        if (etag is not null && !BevelExport.IsExporting(http))
        {
            http.Response.Headers.ETag = etag;
            if (http.Request.Headers.IfNoneMatch.Any(v => v is not null && v.Split(',').Any(t => t.Trim() == etag || t.Trim() == "*")))
            {
                http.Response.StatusCode = StatusCodes.Status304NotModified;
                return;
            }
        }

        BevelReexecution.ApplyStatus(http, statusCode);
        http.Response.ContentType = contentType;
        http.Response.ContentLength = body.Length;
        if (!HttpMethods.IsHead(http.Request.Method))
            await http.Response.Body.WriteAsync(body, http.RequestAborted);
    }

    private sealed class StringResult(string content, BevelMinifyFormat format, bool? minify, int statusCode) : IResult
    {
        public async Task ExecuteAsync(HttpContext http)
        {
            var text = content;
            if (format == BevelMinifyFormat.Html) text = BevelHtmlLinks.Apply(text, http);
            var services = http.RequestServices;
            var opts = services.GetRequiredService<IOptions<BevelMinifyOptions>>().Value;
            var enabled = format switch
            {
                BevelMinifyFormat.Css => opts.Css,
                BevelMinifyFormat.JavaScript => opts.JavaScript,
                _ => opts.Html
            };
            var active = minify ?? (enabled && services.GetRequiredService<MinifyActivation>().IsActive(http) &&
                                    http.GetEndpoint()?.Metadata.GetMetadata<SkipMinificationAttribute>() is null);
            if (active)
                text = services.GetRequiredService<IBevelMinifier>()
                    .Minify(text, format, http.Request.Path.Value).Code;
            await Write(http, new UTF8Encoding(false).GetBytes(text), MinifyFormats.GetContentType(format),
                statusCode, null);
        }
    }

    private sealed class FileResult(BevelMinifyFormat format, IReadOnlyList<string> paths,
        BevelMinifyFileOptions options, int statusCode, string? identity = null,
        IReadOnlyList<MinifySource>? resolved = null) : IResult
    {
        public async Task ExecuteAsync(HttpContext http)
        {
            var sp = http.RequestServices;
            var sources = resolved ?? paths.Select(p => MinifySource.Resolve(sp.GetRequiredService<IHostEnvironment>(), p)).ToList();
            var id = identity ?? "file:" + http.Request.Path.Value + "|" +
                string.Join('|', sources.Select(static s => s.FullPath)) + ":" + (int)format;
            var content = sp.GetRequiredService<MinifiedFileCache>().Get(http, id, format, sources, options);
            await Write(http, content.Bytes, MinifyFormats.GetContentType(format), statusCode, content.ETag);
        }
    }
}
