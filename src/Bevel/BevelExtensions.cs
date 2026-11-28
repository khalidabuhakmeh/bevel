using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Bevel;

/// <summary>
///     Dependency injection and application lifecycle extensions for Bevel.
///     Designed to integrate additively into any ASP.NET Core application.
/// </summary>
public static class BevelExtensions
{
    /// <summary>
    ///     Adds Bevel static page rendering, endpoint registry, and static exporter services,
    ///     and automatically registers prebuild-generated data interfaces/implementations found on the entry assembly.
    /// </summary>
    public static IServiceCollection AddBevel(
        this IServiceCollection services,
        Action<BevelOptions>? configure = null,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<BevelOptions>();
        if (configure is not null) services.Configure(configure);

        services.TryAddSingleton<BevelEndpointRegistry>();
        services.TryAddSingleton<BevelRazorRenderer>();
        services.TryAddSingleton<BevelStaticExporter>();
        services.TryAddScoped<ISiteLinks, SiteLinks>();
        services.TryAddScoped<BevelExportState>();
        services.TryAddSingleton<BevelExportedFileServer>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, BevelStartupFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BevelRouteTableLogger>());

        BevelExportMode.Register(services);

        var assembliesToScan = new HashSet<Assembly>();
        if (Assembly.GetEntryAssembly() is { } entry) assembliesToScan.Add(entry);
        assembliesToScan.Add(Assembly.GetCallingAssembly());
        foreach (var asm in additionalAssemblies)
            if (asm is not null)
                assembliesToScan.Add(asm);

        foreach (var asm in assembliesToScan) RegisterGeneratedDataFromAssembly(services, asm);

        return services;
    }

    /// <summary>
    ///     Recommended entry point for web apps. Calls
    ///     <see cref="AddBevel(IServiceCollection, Action{BevelOptions}?, Assembly[])" />
    ///     and additionally makes the export-mode no-op server win regardless of whether a server
    ///     (<c>UseKestrel()</c>, <c>UseTestServer()</c>, a manual <c>IServer</c> registration) is registered after this call.
    ///     Requires the default service provider (it uses <c>ConfigureContainer&lt;IServiceCollection&gt;</c>).
    /// </summary>
    public static WebApplicationBuilder AddBevel(
        this WebApplicationBuilder builder,
        Action<BevelOptions>? configure = null,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var assemblies = additionalAssemblies.Append(Assembly.GetCallingAssembly()).ToArray();
        builder.Services.AddBevel(configure, assemblies);
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) => BevelExportMode.DecorateServer(services));
        return builder;
    }

    /// <summary>
    ///     Explicitly registers prebuild-generated <see cref="BevelDataRegistrationAttribute" /> services from an assembly.
    /// </summary>
    public static IServiceCollection AddBevelDataFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);
        RegisterGeneratedDataFromAssembly(services, assembly);
        return services;
    }

    /// <summary>
    ///     Exports all mapped Bevel static endpoints to disk.
    /// </summary>
    public static Task<BevelExportResult> ExportStaticSiteAsync(
        this IHost host,
        string? outputDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host is IEndpointRouteBuilder routes)
            host.Services.GetRequiredService<BevelEndpointRegistry>().RootRouteBuilder ??= routes;

        var exporter = host.Services.GetRequiredService<BevelStaticExporter>();
        return exporter.ExportAsync(outputDirectory, cancellationToken);
    }

    private static void RegisterGeneratedDataFromAssembly(IServiceCollection services, Assembly assembly)
    {
        var attributes = assembly.GetCustomAttributes<BevelDataRegistrationAttribute>();
        foreach (var attr in attributes)
        {
            services.TryAddSingleton(attr.ImplementationType);
            services.TryAddSingleton(attr.InterfaceType, sp => sp.GetRequiredService(attr.ImplementationType));
        }
    }
}
