using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Strop;

/// <summary>
/// Renders Razor components (<c>.razor</c>) into static HTML strings using ASP.NET Core's <see cref="HtmlRenderer"/>,
/// respecting component <c>@layout</c> directives and <see cref="StropOptions.DefaultLayout"/>.
/// </summary>
internal sealed class StropRazorRenderer
{
    private readonly IServiceProvider _services;
    private readonly ILoggerFactory _loggerFactory;
    private readonly StropOptions _options;

    public StropRazorRenderer(
        IServiceProvider services,
        ILoggerFactory loggerFactory,
        IOptions<StropOptions> options)
    {
        _services = services;
        _loggerFactory = loggerFactory;
        _options = options.Value;
    }

    public Task<string> RenderAsync<TComponent>(
        IDictionary<string, object?>? parameters = null,
        IServiceProvider? requestServices = null)
        where TComponent : IComponent
        => RenderAsync(typeof(TComponent), parameters, requestServices);

    public async Task<string> RenderAsync(
        Type componentType,
        IDictionary<string, object?>? parameters = null,
        IServiceProvider? requestServices = null)
    {
        ArgumentNullException.ThrowIfNull(componentType);
        if (!typeof(IComponent).IsAssignableFrom(componentType))
        {
            throw new ArgumentException($"Type '{componentType.FullName}' does not implement IComponent.", nameof(componentType));
        }

        var sp = requestServices ?? _services;
        await using var htmlRenderer = new HtmlRenderer(sp, _loggerFactory);

        var html = await htmlRenderer.Dispatcher.InvokeAsync(async () =>
        {
            var layoutType = ResolveLayoutType(componentType);
            if (layoutType is not null)
            {
                RenderFragment body = builder =>
                {
                    builder.OpenComponent(0, componentType);
                    if (parameters is not null)
                    {
                        foreach (var (key, value) in parameters)
                        {
                            builder.AddComponentParameter(1, key, value);
                        }
                    }
                    builder.CloseComponent();
                };

                var layoutParams = ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(LayoutView.Layout)] = layoutType,
                    [nameof(LayoutView.ChildContent)] = body
                });

                var output = await htmlRenderer.RenderComponentAsync<LayoutView>(layoutParams);
                return output.ToHtmlString();
            }

            var parameterView = parameters is { Count: > 0 }
                ? ParameterView.FromDictionary(new Dictionary<string, object?>(parameters))
                : ParameterView.Empty;

            var root = await htmlRenderer.RenderComponentAsync(componentType, parameterView);
            return root.ToHtmlString();
        });

        return NormalizeDoctype(html);
    }

    private Type? ResolveLayoutType(Type componentType)
    {
        if (componentType.GetCustomAttribute<StropNoLayoutAttribute>() is not null)
        {
            return null;
        }

        var layoutAttr = componentType.GetCustomAttribute<LayoutAttribute>();
        return layoutAttr?.LayoutType ?? _options.DefaultLayout;
    }

    private string NormalizeDoctype(string html)
    {
        if (!_options.PrependDoctype || string.IsNullOrWhiteSpace(html))
        {
            return html;
        }

        var trimmed = html.TrimStart();
        if (trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("<!doctype", StringComparison.OrdinalIgnoreCase))
        {
            return "<!DOCTYPE html>\n" + trimmed;
        }

        return html;
    }
}
