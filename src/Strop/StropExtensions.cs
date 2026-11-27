using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Strop;

/// <summary>
/// Dependency injection and application lifecycle extensions for Strop.
/// Designed to integrate additively into any ASP.NET Core application.
/// </summary>
public static class StropExtensions
{
    /// <summary>
    /// Adds Strop static page rendering, endpoint registry, and static exporter services,
    /// and automatically registers prebuild-generated data interfaces/implementations found on the entry assembly.
    /// </summary>
    public static IServiceCollection AddStrop(
        this IServiceCollection services,
        Action<StropOptions>? configure = null,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<StropOptions>();
        if (configure is not null)
        {
            services.Configure(configure);
        }

        services.TryAddSingleton<StropEndpointRegistry>();
        services.TryAddSingleton<StropRazorRenderer>();
        services.TryAddSingleton<StropStaticExporter>();
        services.TryAddScoped<ISiteLinks, SiteLinks>();
        services.TryAddScoped<StropExportState>();
        services.TryAddSingleton<StropExportedFileServer>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<Microsoft.AspNetCore.Hosting.IStartupFilter, StropStartupFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, StropRouteTableLogger>());

        StropExportMode.Register(services);

        var assembliesToScan = new HashSet<Assembly>();
        if (Assembly.GetEntryAssembly() is { } entry)
        {
            assembliesToScan.Add(entry);
        }
        assembliesToScan.Add(Assembly.GetCallingAssembly());
        foreach (var asm in additionalAssemblies)
        {
            if (asm is not null)
            {
                assembliesToScan.Add(asm);
            }
        }

        foreach (var asm in assembliesToScan)
        {
            RegisterGeneratedDataFromAssembly(services, asm);
        }

        return services;
    }

    /// <summary>
    /// Recommended entry point for web apps. Calls <see cref="AddStrop(IServiceCollection, Action{StropOptions}?, Assembly[])"/>
    /// and additionally makes the export-mode no-op server win regardless of whether a server
    /// (<c>UseKestrel()</c>, <c>UseTestServer()</c>, a manual <c>IServer</c> registration) is registered after this call.
    /// Requires the default service provider (it uses <c>ConfigureContainer&lt;IServiceCollection&gt;</c>).
    /// </summary>
    public static WebApplicationBuilder AddStrop(
        this WebApplicationBuilder builder,
        Action<StropOptions>? configure = null,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var assemblies = additionalAssemblies.Append(Assembly.GetCallingAssembly()).ToArray();
        builder.Services.AddStrop(configure, assemblies);
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) => StropExportMode.DecorateServer(services));
        return builder;
    }

    /// <summary>
    /// Explicitly registers prebuild-generated <see cref="StropDataRegistrationAttribute"/> services from an assembly.
    /// </summary>
    public static IServiceCollection AddStropDataFromAssembly(this IServiceCollection services, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(assembly);
        RegisterGeneratedDataFromAssembly(services, assembly);
        return services;
    }

    /// <summary>
    /// Exports all mapped Strop static endpoints to disk.
    /// </summary>
    public static Task<StropExportResult> ExportStaticSiteAsync(
        this IHost host,
        string? outputDirectory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host is Microsoft.AspNetCore.Routing.IEndpointRouteBuilder routes)
        {
            host.Services.GetRequiredService<StropEndpointRegistry>().RootRouteBuilder ??= routes;
        }

        var exporter = host.Services.GetRequiredService<StropStaticExporter>();
        return exporter.ExportAsync(outputDirectory, cancellationToken);
    }

    private static void RegisterGeneratedDataFromAssembly(IServiceCollection services, Assembly assembly)
    {
        var attributes = assembly.GetCustomAttributes<StropDataRegistrationAttribute>();
        foreach (var attr in attributes)
        {
            services.TryAddSingleton(attr.ImplementationType);
            services.TryAddSingleton(attr.InterfaceType, sp => sp.GetRequiredService(attr.ImplementationType));

        }
    }
}
