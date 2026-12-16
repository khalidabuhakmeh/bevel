using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Bevel.Minify.Internal;

/// <summary>Minifies rendered HTML, CSS and JavaScript text results.</summary>
internal sealed class MinifyOutputTransform(
    IBevelMinifier minifier,
    MinifyActivation activation,
    IOptions<BevelMinifyOptions> options) : IBevelOutputTransform
{
    private readonly BevelMinifyOptions _options = options.Value;

    public int Order => 1000;

    public bool CanTransform(string contentType, HttpContext context)
    {
        if (!MinifyFormats.TryFromContentType(contentType, out var format) || !IsEnabled(format)) return false;
        if (!activation.IsActive(context)) return false;
        if (context.GetEndpoint()?.Metadata.GetMetadata<SkipMinificationAttribute>() is not null) return false;
        return !context.Items.ContainsKey(MinifyConstants.DoneItemKey);
    }

    public string Transform(string text, string contentType, HttpContext context)
    {
        if (!MinifyFormats.TryFromContentType(contentType, out var format)) return text;
        return minifier.Minify(text, format, context.Request.Path.Value).Code;
    }

    private bool IsEnabled(BevelMinifyFormat format) => format switch
    {
        BevelMinifyFormat.Css => _options.Css,
        BevelMinifyFormat.JavaScript => _options.JavaScript,
        _ => _options.Html
    };
}
