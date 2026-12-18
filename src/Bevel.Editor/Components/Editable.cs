using Bevel.Editor.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Bevel.Editor;

/// <summary>
///     Marks a Razor component region as backed by a Bevel data model (or explicit project-relative data file) so it can
///     be highlighted and edited locally from the Bevel dev bar.
///     <para>
///         In <c>Production</c>, during <c>--bevel-build</c> static exports, or when <c>Bevel.Editor</c> is inactive,
///         this component renders only <see cref="ChildContent" /> with zero extra markup or attributes. In local
///         <c>Development</c> requests, it emits lightweight HTML comment boundaries around <see cref="ChildContent" />
///         so CSS Grid, Flexbox, tables, and <c>:nth-child</c> selectors are never disturbed.
///     </para>
/// </summary>
/// <typeparam name="TModel">Type of the data model passed through to <see cref="ChildContent" />.</typeparam>
public sealed class Editable<TModel> : ComponentBase
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    /// <summary>
    ///     The Bevel data model (single item, list dataset, LINQ projection, or tuple of models) that backs this region.
    ///     Passed directly to <see cref="ChildContent" /> as <c>@context</c>.
    /// </summary>
    [Parameter]
    public TModel? Model { get; set; }

    /// <summary>Content to render, receiving <see cref="Model" /> as its template context.</summary>
    [Parameter]
    public RenderFragment<TModel>? ChildContent { get; set; }

    /// <summary>
    ///     Optional project-relative file path (for example <c>Data/site.yml</c>) overriding or supplementing model
    ///     provenance resolution.
    /// </summary>
    [Parameter]
    public string? File { get; set; }

    /// <summary>Optional display label shown on the edit-mode overlay badge and drawer breadcrumb.</summary>
    [Parameter]
    public string? Label { get; set; }

    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (ChildContent is null) return;

        var collector = Services.GetService(typeof(EditorRegionCollector)) as EditorRegionCollector;
        if (collector is null || !collector.Enabled)
        {
            ChildContent(Model!)(builder);
            return;
        }

        var regionId = collector.Register(Model, typeof(TModel), File, Label);
        if (regionId is null)
        {
            ChildContent(Model!)(builder);
            return;
        }

        builder.AddMarkupContent(0, $"<!--bevel:edit:start:{regionId}-->");
        ChildContent(Model!)(builder);
        builder.AddMarkupContent(1, $"<!--bevel:edit:end:{regionId}-->");
    }
}
