using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel;

/// <summary>
///     Rewrites rendered text responses (HTML, CSS, text, XML) after Bevel's own link rewriting and before the
///     response is encoded and written. Register implementations in DI.
/// </summary>
public interface IBevelOutputTransform
{
    /// <summary>Ordering among transforms; lower values run first. Ties keep registration order.</summary>
    int Order { get; }

    /// <summary>Whether this transform applies to the given response content type.</summary>
    /// <param name="contentType">The response content type, e.g. <c>text/html; charset=utf-8</c>.</param>
    /// <param name="context">The current HTTP context.</param>
    bool CanTransform(string contentType, HttpContext context);

    /// <summary>Transforms the rendered text and returns the replacement.</summary>
    /// <param name="text">The rendered text.</param>
    /// <param name="contentType">The response content type.</param>
    /// <param name="context">The current HTTP context.</param>
    string Transform(string text, string contentType, HttpContext context);
}

/// <summary>Applies link rewriting and registered <see cref="IBevelOutputTransform" />s to rendered text.</summary>
internal static class BevelOutputPipeline
{
    public static string Apply(string text, string contentType, HttpContext httpContext)
    {
        if (contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
            text = BevelHtmlLinks.Apply(text, httpContext);

        var transforms = httpContext.RequestServices.GetServices<IBevelOutputTransform>();
        IBevelOutputTransform[] list = transforms as IBevelOutputTransform[] ?? transforms.ToArray();
        if (list.Length == 0) return text;

        foreach (var transform in list.OrderBy(t => t.Order))
            if (transform.CanTransform(contentType, httpContext))
                text = transform.Transform(text, contentType, httpContext);
        return text;
    }
}
