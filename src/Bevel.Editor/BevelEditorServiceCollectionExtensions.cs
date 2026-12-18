using Bevel.Editor.Internal;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bevel.Editor;

/// <summary>DI registration for the local-only <c>Bevel.Editor</c> add-on.</summary>
public static class BevelEditorServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the local-only Bevel data editor: the <c>Edit</c> toggle in the Bevel dev bar, model-to-file
    ///     provenance resolution for <see cref="Editable{TModel}" />, and loopback-only local file editing endpoints.
    ///     No middleware or endpoints are added outside <c>Development</c> or during <c>--bevel-build</c>.
    /// </summary>
    public static IServiceCollection AddBevelEditor(
        this IServiceCollection services,
        Action<BevelEditorOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (configure is not null) services.Configure(configure);

        services.AddBevelDevToolsAction<EditorDevToolsAction>();
        services.TryAddSingleton<EditorProvenanceStore>();
        services.TryAddSingleton<EditorFileService>();
        services.TryAddScoped<EditorRegionCollector>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, EditorStartupFilter>());
        return services;
    }
}
