using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace Bevel;

/// <summary>
///     Factory methods for creating static-friendly ASP.NET Core <see cref="IResult" /> responses
///     from Razor components, HTML, XML, JSON, or plain text.
/// </summary>
public static class BevelResults
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> PropertyCache = new();

    /// <summary>Clears cached parameter-property lookups (used by .NET Hot Reload).</summary>
    internal static void ClearCache() => PropertyCache.Clear();

    /// <summary>
    ///     Renders the Razor component <typeparamref name="TComponent" /> with parameters taken from an object's
    ///     properties.
    /// </summary>
    public static IResult Razor<TComponent>(object? parameters = null, int statusCode = StatusCodes.Status200OK)
        where TComponent : IComponent
    {
        return new BevelRazorResult(typeof(TComponent), ToParameterDictionary(parameters), statusCode);
    }

    /// <summary>Renders the Razor component <typeparamref name="TComponent" /> with the given parameters.</summary>
    public static IResult Razor<TComponent>(IDictionary<string, object?> parameters,
        int statusCode = StatusCodes.Status200OK)
        where TComponent : IComponent
    {
        return new BevelRazorResult(typeof(TComponent), new Dictionary<string, object?>(parameters), statusCode);
    }

    /// <summary>Renders a Razor component with parameters taken from an object's properties.</summary>
    public static IResult Razor(Type componentType, object? parameters = null, int statusCode = StatusCodes.Status200OK)
    {
        return new BevelRazorResult(componentType, ToParameterDictionary(parameters), statusCode);
    }

    /// <summary>Renders a Razor component with the given parameters.</summary>
    public static IResult Razor(Type componentType, IDictionary<string, object?>? parameters,
        int statusCode = StatusCodes.Status200OK)
    {
        return new BevelRazorResult(
            componentType,
            parameters is null ? null : new Dictionary<string, object?>(parameters),
            statusCode);
    }

    /// <summary>
    ///     Renders the Razor component <typeparamref name="TComponent" /> as a non-HTML response (for example
    ///     <c>text/plain</c> for <c>llms.txt</c> or <c>application/xml</c> for a feed). <see cref="BevelOptions.DefaultLayout" />,
    ///     doctype normalization, HTML link rewriting and the DevTools toolbar are skipped; an explicit <c>@layout</c> is honored.
    ///     Razor HTML-encodes output: emit raw text with <c>@((MarkupString)value)</c>.
    /// </summary>
    /// <param name="parameters">Component parameters taken from an object's properties.</param>
    /// <param name="contentType">The response content type, e.g. <c>text/plain; charset=utf-8</c>.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    public static IResult Razor<TComponent>(object? parameters, string contentType,
        int statusCode = StatusCodes.Status200OK)
        where TComponent : IComponent
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return new BevelRazorResult(typeof(TComponent), ToParameterDictionary(parameters), statusCode, contentType);
    }

    /// <summary>
    ///     As <see cref="Razor{TComponent}(object?, string, int)" /> with an explicit parameter dictionary. A literal
    ///     <c>null</c> binds here (the most specific overload) and means "no parameters".
    /// </summary>
    /// <param name="parameters">Component parameters, or <c>null</c> for none.</param>
    /// <param name="contentType">The response content type, e.g. <c>application/xml; charset=utf-8</c>.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    public static IResult Razor<TComponent>(IDictionary<string, object?>? parameters, string contentType,
        int statusCode = StatusCodes.Status200OK)
        where TComponent : IComponent
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return new BevelRazorResult(typeof(TComponent),
            parameters is null ? null : new Dictionary<string, object?>(parameters), statusCode, contentType);
    }

    /// <summary>As <see cref="Razor{TComponent}(object?, string, int)" /> for a component <see cref="Type" />.</summary>
    /// <param name="componentType">The component type.</param>
    /// <param name="parameters">Component parameters taken from an object's properties.</param>
    /// <param name="contentType">The response content type.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    public static IResult Razor(Type componentType, object? parameters, string contentType,
        int statusCode = StatusCodes.Status200OK)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return new BevelRazorResult(componentType, ToParameterDictionary(parameters), statusCode, contentType);
    }

    /// <summary>As <see cref="Razor(Type, object?, string, int)" /> with an explicit parameter dictionary.</summary>
    /// <param name="componentType">The component type.</param>
    /// <param name="parameters">Component parameters.</param>
    /// <param name="contentType">The response content type.</param>
    /// <param name="statusCode">The HTTP status code.</param>
    public static IResult Razor(Type componentType, IDictionary<string, object?>? parameters, string contentType,
        int statusCode = StatusCodes.Status200OK)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        return new BevelRazorResult(componentType,
            parameters is null ? null : new Dictionary<string, object?>(parameters), statusCode, contentType);
    }

    /// <summary>Returns an HTML document.</summary>
    public static IResult Html(string html, int statusCode = StatusCodes.Status200OK)
    {
        return new BevelContentResult(html, "text/html; charset=utf-8", statusCode);
    }

    /// <summary>Returns an XML document.</summary>
    public static IResult Xml(string xml, int statusCode = StatusCodes.Status200OK)
    {
        return new BevelContentResult(xml, "application/xml; charset=utf-8", statusCode);
    }

    /// <summary>Returns plain text (or another text content type).</summary>
    public static IResult Text(string content, string contentType = "text/plain; charset=utf-8",
        int statusCode = StatusCodes.Status200OK)
    {
        return new BevelContentResult(content, contentType, statusCode);
    }

    /// <summary>Returns a JSON value.</summary>
    public static IResult Json<T>(T value, JsonSerializerOptions? options = null,
        int statusCode = StatusCodes.Status200OK)
    {
        return new BevelContentResult(
            null, "application/json; charset=utf-8", statusCode,
            ctx =>
            {
                var serializer = options
                                 ?? ctx.RequestServices
                                     .GetService<
                                         IOptions<
                                             JsonOptions>>()?.Value.SerializerOptions
                                 ?? new JsonSerializerOptions(JsonSerializerDefaults.Web);
                return JsonSerializer.SerializeToUtf8Bytes(value, serializer);
            });
    }

    internal static Dictionary<string, object?>? ToParameterDictionary(object? parameters)
    {
        if (parameters is null) return null;

        if (parameters is IDictionary<string, object?> dict) return new Dictionary<string, object?>(dict);

        var props = PropertyCache.GetOrAdd(
            parameters.GetType(),
            static t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance));

        var result = new Dictionary<string, object?>(props.Length);
        foreach (var prop in props)
            if (prop.GetIndexParameters().Length == 0)
                result[prop.Name] = prop.GetValue(parameters);

        return result;
    }
}

/// <summary>
///     An ASP.NET Core <see cref="IResult" /> that renders a Razor component using <see cref="BevelRazorRenderer" />
///     without requiring MVC or interactive Blazor endpoints.
/// </summary>
internal sealed class BevelRazorResult : IResult
{
    public BevelRazorResult(
        Type componentType,
        IReadOnlyDictionary<string, object?>? parameters = null,
        int statusCode = StatusCodes.Status200OK,
        string contentType = "text/html; charset=utf-8")
    {
        ArgumentNullException.ThrowIfNull(componentType);
        ComponentType = componentType;
        Parameters = parameters;
        StatusCode = statusCode;
        ContentType = contentType;
    }

    public string ContentType { get; }
    internal bool IsHtml => ContentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase);

    /// <summary>The item this page was mapped from (exposed through <see cref="IBevelPageContext.Item" />).</summary>
    internal object? Item { get; init; }

    public Type ComponentType { get; }
    public IReadOnlyDictionary<string, object?>? Parameters { get; }
    public int StatusCode { get; }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var renderer = httpContext.RequestServices.GetRequiredService<BevelRazorRenderer>();
        var paramDict = Parameters is null ? null : new Dictionary<string, object?>(Parameters);
        httpContext.RequestServices.GetService<BevelPageContext>()
            ?.Set(httpContext.Request.Path.Value ?? "/", Item, ComponentType);
        var html = await renderer.RenderAsync(ComponentType, paramDict, httpContext.RequestServices, IsHtml);
        html = BevelOutputPipeline.Apply(html, ContentType, httpContext);

        var body = new UTF8Encoding(false).GetBytes(html);
        BevelReexecution.ApplyStatus(httpContext, StatusCode);
        httpContext.Response.ContentType = ContentType;
        httpContext.Response.ContentLength = body.Length;
        if (!HttpMethods.IsHead(httpContext.Request.Method))
            await httpContext.Response.Body.WriteAsync(body, httpContext.RequestAborted);
    }
}

/// <summary>Applies <see cref="BevelOptions.RewriteHtmlLinks" /> to a rendered HTML response.</summary>
internal static class BevelHtmlLinks
{
    public static string Apply(string html, HttpContext httpContext)
    {
        var services = httpContext.RequestServices;
        if (services.GetService<IOptions<BevelOptions>>()?.Value.RewriteHtmlLinks != true) return html;
        return services.GetService<ISiteLinks>() is SiteLinks links
            ? BevelHtmlLinkRewriter.Rewrite(html, links.EffectivePathBase(), links.EffectiveFingerprints())
            : html;
    }
}

/// <summary>
///     Status-code and error-handler re-execution (<c>UseStatusCodePagesWithReExecute</c>, <c>UseExceptionHandler</c>) run
///     an endpoint after the
///     original response already has its status (404, 500, …). The re-executed page must keep that status instead of
///     resetting it to 200.
/// </summary>
internal static class BevelReexecution
{
    private const string OriginalStatusKey = "Bevel.ReexecutedOriginalStatus";

    public static bool IsReexecuting(HttpContext context)
    {
        return context.Features.Get<IStatusCodeReExecuteFeature>() is not null
               || context.Features.Get<IExceptionHandlerFeature>() is not null;
    }

    /// <summary>
    ///     Called before the endpoint's handler pipeline. ASP.NET Core's filtered minimal-API pipeline skips the handler when
    ///     the response status is
    ///     already &gt;= 400, so under re-execution the status is reset to 200 for the endpoint (user filters and handler run
    ///     normally) and the original
    ///     status is stashed for Bevel results to write. A user filter that short-circuits with its own status keeps it.
    /// </summary>
    public static void BeginEndpoint(HttpContext context)
    {
        if (IsReexecuting(context) && context.Response.StatusCode >= 400 && !context.Response.HasStarted)
        {
            context.Items[OriginalStatusKey] = context.Response.StatusCode;
            context.Response.StatusCode = StatusCodes.Status200OK;
        }
    }

    /// <summary>Sets the result's status, except under re-execution where the original (error) status is preserved.</summary>
    public static void ApplyStatus(HttpContext context, int statusCode)
    {
        if (context.Items.TryGetValue(OriginalStatusKey, out var original) && original is int status)
            context.Response.StatusCode = status;
        else if (!IsReexecuting(context)) context.Response.StatusCode = statusCode;
    }
}

/// <summary>
///     Content result with <c>Results.Content</c>/<c>Results.Json</c> parity: encodes with the charset declared in the
///     content type (UTF-8 when none
///     or unknown, with the header kept consistent), sets Content-Length to the encoded byte length for GET and HEAD alike
///     (HEAD writes no body),
///     and keeps the original status under status-code / exception-handler re-execution.
/// </summary>
internal sealed class BevelContentResult : IResult
{
    private readonly Func<HttpContext, byte[]>? _bytes;
    private readonly string? _content;
    private readonly string _contentType;
    private readonly int _statusCode;

    static BevelContentResult()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // windows-125x, shift_jis, … by charset name
    }

    public BevelContentResult(string? content, string contentType, int statusCode,
        Func<HttpContext, byte[]>? bytes = null)
    {
        _content = content;
        _contentType = contentType;
        _statusCode = statusCode;
        _bytes = bytes;
    }

    public async Task ExecuteAsync(HttpContext httpContext)
    {
        byte[] body;
        string contentType;
        if (_bytes is not null)
        {
            body = _bytes(httpContext);
            contentType = _contentType;
        }
        else
        {
            (var encoding, contentType) = ResolveEncoding(_contentType);
            var text = _content ?? string.Empty;
            text = BevelOutputPipeline.Apply(text, contentType, httpContext);
            body = encoding.GetBytes(text);
        }

        BevelReexecution.ApplyStatus(httpContext, _statusCode);
        httpContext.Response.ContentType = contentType;
        httpContext.Response.ContentLength = body.Length;
        if (!HttpMethods.IsHead(httpContext.Request.Method))
            await httpContext.Response.Body.WriteAsync(body, httpContext.RequestAborted);
    }

    /// <summary>
    ///     The encoding named by the content type's charset (UTF-8 if absent/unknown) and a content type whose charset
    ///     matches it.
    /// </summary>
    internal static (Encoding Encoding, string ContentType) ResolveEncoding(string contentType)
    {
        if (MediaTypeHeaderValue.TryParse(contentType, out var media) && media.Charset.HasValue)
            try
            {
                var encoding = Encoding.GetEncoding(media.Charset.Value.Trim('"'));
                return (encoding, contentType);
            }
            catch (ArgumentException)
            {
                media.Charset = "utf-8";
                return (new UTF8Encoding(false), media.ToString());
            }

        return (new UTF8Encoding(false), media is null ? contentType : $"{media.MediaType.Value}; charset=utf-8");
    }
}
