using System.Text;
using Microsoft.Extensions.Options;

namespace Bevel.Minify.Internal;

/// <summary>Minifies copied <c>.css</c>, <c>.js</c>, <c>.mjs</c>, <c>.html</c> and <c>.htm</c> assets on export.</summary>
internal sealed class MinifyAssetTransform : IBevelAssetTransform
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private readonly ExcludeMatcher _exclude;
    private readonly IBevelMinifier _minifier;
    private readonly BevelMinifyOptions _options;

    public MinifyAssetTransform(IBevelMinifier minifier, IOptions<BevelMinifyOptions> options)
    {
        _minifier = minifier;
        _options = options.Value;
        _exclude = new ExcludeMatcher(_options.Exclude);
    }

    public bool CanTransform(string relativePath)
    {
        if (!_options.MinifyAssetsOnExport) return false;
        if (!MinifyFormats.TryDetect(relativePath, out var format, out _)) return false;
        var enabled = format switch
        {
            BevelMinifyFormat.Css => _options.Css,
            BevelMinifyFormat.JavaScript => _options.JavaScript,
            _ => _options.Html
        };
        return enabled && !_exclude.IsExcluded(relativePath);
    }

    public async ValueTask TransformAsync(Stream source, Stream destination, string relativePath,
        CancellationToken cancellationToken)
    {
        MinifyFormats.TryDetect(relativePath, out var format, out _);
        string text;
        using (var reader = new StreamReader(source, Encoding.UTF8, true, -1, true))
        {
            text = await reader.ReadToEndAsync(cancellationToken);
        }

        var minified = _minifier.Minify(text, format, relativePath).Code;
        await using var writer = new StreamWriter(destination, Utf8NoBom, -1, true);
        await writer.WriteAsync(minified.AsMemory(), cancellationToken);
        await writer.FlushAsync(cancellationToken);
    }
}
