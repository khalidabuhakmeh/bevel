using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Bevel.Minify.Internal;

/// <summary>Cached, stamp-validated minified output of one or more source files.</summary>
internal sealed record MinifiedContent(byte[] Bytes, string ETag, bool Minified);

/// <summary>Caches minified file output, revalidating by last-write time and length on every request.</summary>
internal sealed class MinifiedFileCache(
    IBevelMinifier minifier,
    MinifyActivation activation,
    ExcludeMatcher exclude,
    IOptions<BevelMinifyOptions> options)
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);
    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private readonly BevelMinifyOptions _options = options.Value;

    public MinifiedContent Get(HttpContext context, string identity, BevelMinifyFormat format,
        IReadOnlyList<MinifySource> sources, BevelMinifyFileOptions fileOptions)
    {
        foreach (var source in sources) source.Revalidate();
        var minify = ShouldMinify(context, format, sources, fileOptions);
        var key = $"{identity}|{(minify ? 1 : 0)}|{context.Request.PathBase.Value}";
        var entry = _entries.GetOrAdd(key, static _ => new Entry());
        var stamps = Stat(sources);
        var current = entry.Value;
        if (current is not null && current.Matches(stamps, fileOptions)) return current.Content;

        lock (entry)
        {
            foreach (var source in sources) source.Revalidate();
            stamps = Stat(sources);
            current = entry.Value;
            if (current is not null && current.Matches(stamps, fileOptions)) return current.Content;
            var content = Build(context, format, sources, fileOptions, minify);
            entry.Value = new Built(stamps, content, fileOptions.ConfigureCss, fileOptions.ConfigureJavaScript, fileOptions.ConfigureHtml);
            return content;
        }
    }

    private bool ShouldMinify(HttpContext context, BevelMinifyFormat format, IReadOnlyList<MinifySource> sources,
        BevelMinifyFileOptions fileOptions)
    {
        if (fileOptions.Minify is { } forced) return forced;
        if (!activation.IsActive(context)) return false;
        if (context.GetEndpoint()?.Metadata.GetMetadata<SkipMinificationAttribute>() is not null) return false;
        var enabled = format switch
        {
            BevelMinifyFormat.Css => _options.Css,
            BevelMinifyFormat.JavaScript => _options.JavaScript,
            _ => _options.Html
        };
        if (!enabled) return false;
        return !(sources.Count == 1 && exclude.IsExcluded(sources[0].Relative));
    }

    private MinifiedContent Build(HttpContext context, BevelMinifyFormat format, IReadOnlyList<MinifySource> sources,
        BevelMinifyFileOptions fileOptions, bool minify)
    {
        var parts = sources.Select(static s => File.ReadAllText(s.FullPath, Utf8NoBom)).ToList();
        var text = string.Join(format == BevelMinifyFormat.JavaScript ? ";\n" : "\n", parts);
        if (format == BevelMinifyFormat.Html) text = BevelHtmlLinks.Apply(text, context);
        var minified = false;
        if (minify)
        {
            var result = minifier.Minify(text, format, sources[0].Relative, fileOptions.ConfigureHtml,
                fileOptions.ConfigureCss, fileOptions.ConfigureJavaScript);
            text = result.Code;
            minified = result.Minified;
        }

        var bytes = Utf8NoBom.GetBytes(text);
        var etag = "W/\"" + Convert.ToHexString(SHA256.HashData(bytes))[..16].ToLowerInvariant() + "\"";
        return new MinifiedContent(bytes, etag, minified);
    }

    private static (DateTime, long)[] Stat(IReadOnlyList<MinifySource> sources)
    {
        var stamps = new (DateTime, long)[sources.Count];
        for (var i = 0; i < stamps.Length; i++)
        {
            var info = new FileInfo(sources[i].FullPath);
            stamps[i] = info.Exists ? (info.LastWriteTimeUtc, info.Length) : (DateTime.MinValue, -1);
        }

        return stamps;
    }

    private sealed class Entry
    {
        public volatile Built? Value;
    }

    private sealed record Built((DateTime, long)[] Stamps, MinifiedContent Content,
        Action<NUglify.Css.CssSettings>? Css, Action<NUglify.JavaScript.CodeSettings>? Js,
        Action<NUglify.Html.HtmlSettings>? Html)
    {
        public bool Matches((DateTime, long)[] stamps, BevelMinifyFileOptions o) =>
            Stamps.SequenceEqual(stamps) && Equals(Css, o.ConfigureCss) && Equals(Js, o.ConfigureJavaScript) &&
            Equals(Html, o.ConfigureHtml);
    }
}
