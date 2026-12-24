using System.Reflection;
using System.Runtime.CompilerServices;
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
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddBevel(
        this IServiceCollection services,
        Action<BevelOptions>? configure = null,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOptions<BevelOptions>();
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<Microsoft.Extensions.Options.IConfigureOptions<BevelOptions>, BevelConfigurationBinder>());
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<Microsoft.Extensions.Options.IValidateOptions<BevelOptions>, BevelOptionsValidator>());
        if (configure is not null) services.Configure(configure);
        return AddBevelCore(services, Assembly.GetCallingAssembly(), additionalAssemblies);
    }

    /// <summary>
    ///     Like <see cref="AddBevel(IServiceCollection, Action{BevelOptions}?, Assembly[])" />, but
    ///     <paramref name="configure" /> also receives the <see cref="IServiceProvider" /> so options can use registered
    ///     services. Runs after configuration binding (the <c>Bevel</c> section).
    /// </summary>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static IServiceCollection AddBevel(
        this IServiceCollection services,
        Action<BevelOptions, IServiceProvider> configure,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        services.AddOptions<BevelOptions>();
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<Microsoft.Extensions.Options.IConfigureOptions<BevelOptions>, BevelConfigurationBinder>());
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<Microsoft.Extensions.Options.IValidateOptions<BevelOptions>, BevelOptionsValidator>());
        services.AddOptions<BevelOptions>().Configure<IServiceProvider>(configure);
        return AddBevelCore(services, Assembly.GetCallingAssembly(), additionalAssemblies);
    }

    private sealed class BevelConfigurationBinder(IServiceProvider services)
        : Microsoft.Extensions.Options.IConfigureOptions<BevelOptions>
    {
        public void Configure(BevelOptions options)
        {
            var section = services.GetService<Microsoft.Extensions.Configuration.IConfiguration>()?.GetSection("Bevel");
            if (section is not null) Microsoft.Extensions.Configuration.ConfigurationBinder.Bind(section, options);
        }
    }

    private static IServiceCollection AddBevelCore(IServiceCollection services, Assembly callingAssembly,
        Assembly[] additionalAssemblies)
    {
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BevelOptionsStartupValidator>());

        services.TryAddSingleton<BevelEndpointRegistry>();
        services.TryAddSingleton<BevelRazorRenderer>();
        services.TryAddSingleton<BevelStaticExporter>();
        services.TryAddSingleton<Microsoft.AspNetCore.Http.IHttpContextAccessor,
            Microsoft.AspNetCore.Http.HttpContextAccessor>();
        services.TryAddScoped<ISiteLinks, SiteLinks>();
        services.TryAddScoped<BevelPageContext>();
        services.TryAddScoped<IBevelPageContext>(sp => sp.GetRequiredService<BevelPageContext>());
        services.TryAddScoped<BevelExportState>();
        services.TryAddSingleton<BevelExportProgress>();
        services.TryAddSingleton<BevelExportedFileServer>();
        services.TryAddSingleton<BevelProductionFingerprintStore>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, BevelStartupFilter>());
        services.TryAddEnumerable(ServiceDescriptor
            .Singleton<Microsoft.AspNetCore.Routing.MatcherPolicy, BevelWebRootFileMatcherPolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Transient<IStartupFilter, BevelAssetStartupFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BevelRouteTableLogger>());
        services.TryAddSingleton<BevelStatsProvider>();
        services.TryAddSingleton<BevelDataChangeNotifier>();
        services.TryAddSingleton<IBevelDataChangeNotifier>(sp => sp.GetRequiredService<BevelDataChangeNotifier>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BevelStatsLogger>());

        BevelExportMode.Register(services);
        AddDevTools(services);

        var assembliesToScan = new HashSet<Assembly>();
        if (Assembly.GetEntryAssembly() is { } entry) assembliesToScan.Add(entry);
        assembliesToScan.Add(callingAssembly);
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
    [MethodImpl(MethodImplOptions.NoInlining)]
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
    ///     Like <see cref="AddBevel(WebApplicationBuilder, Action{BevelOptions}?, Assembly[])" />, but
    ///     <paramref name="configure" /> also receives the <see cref="IServiceProvider" />.
    /// </summary>
    [System.Runtime.CompilerServices.OverloadResolutionPriority(-1)]
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static WebApplicationBuilder AddBevel(
        this WebApplicationBuilder builder,
        Action<BevelOptions, IServiceProvider> configure,
        params Assembly[] additionalAssemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(configure);
        var assemblies = additionalAssemblies.Append(Assembly.GetCallingAssembly()).ToArray();
        builder.Services.AddBevel(configure, assemblies);
        builder.Host.ConfigureContainer<IServiceCollection>((_, services) => BevelExportMode.DecorateServer(services));
        return builder;
    }

    /// <summary>
    ///     Registers a step that runs after every successful export, after <see cref="BevelOptions.AfterExport" />
    ///     callbacks and in registration order. The step is resolved from a new scope per export, so it can take
    ///     dependencies. A step that throws fails the export.
    /// </summary>
    public static IServiceCollection AddBevelExportStep<TStep>(this IServiceCollection services)
        where TStep : class, IBevelExportStep
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IBevelExportStep, TStep>();
        return services;
    }

    /// <summary>
    ///     Registers an inline step that runs after every successful export; see
    ///     <see cref="AddBevelExportStep{TStep}" />.
    /// </summary>
    public static IServiceCollection AddBevelExportStep(this IServiceCollection services,
        Func<BevelExportContext, CancellationToken, Task> step)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(step);
        services.AddScoped<IBevelExportStep>(_ => new DelegateExportStep(step));
        return services;
    }

    /// <summary>
    ///     Registers a contributor that adds files to the export after pages render and before it commits; see
    ///     <see cref="IBevelExportFileContributor" />. Resolved from a new scope per export, in registration order.
    /// </summary>
    public static IServiceCollection AddBevelExportFileContributor<TContributor>(this IServiceCollection services)
        where TContributor : class, IBevelExportFileContributor
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IBevelExportFileContributor, TContributor>();
        return services;
    }

    private sealed class DelegateExportStep(Func<BevelExportContext, CancellationToken, Task> step) : IBevelExportStep
    {
        public Task RunAsync(BevelExportContext context, CancellationToken cancellationToken)
        {
            return step(context, cancellationToken);
        }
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

    /// <summary>
    ///     What Bevel processed: datasets (kind, items, files, items removed by processors), build environment and
    ///     duration, warnings, routes, and the last export in this process. <c>ToString()</c> / <c>WriteTo</c> render a table.
    /// </summary>
    public static Task<BevelStats> GetBevelStatsAsync(this IHost host, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(host);
        if (host is IEndpointRouteBuilder routes)
            host.Services.GetRequiredService<BevelEndpointRegistry>().RootRouteBuilder ??= routes;
        return host.Services.GetRequiredService<BevelStatsProvider>().GetAsync(cancellationToken);
    }

    /// <summary>
    ///     Dev tools services. Nothing here is active unless the host is in Development, no export runs and
    ///     <c>BevelOptions.DevTools.Enabled</c> is true: the startup filter then adds no middleware and the logger stays
    ///     silent. The filter is inserted first so its middleware is outermost (before forwarded-headers handling).
    /// </summary>
    private static void AddDevTools(IServiceCollection services)
    {
        services.TryAddSingleton<IDevToolsPeer, DefaultDevToolsPeer>();
        services.TryAddSingleton<DevToolsRunner>();
        services.TryAddSingleton<DevToolsApi>();
        services.TryAddSingleton<BevelDevWatchRegistry>();
        services.TryAddSingleton<DevLiveReloadHub>();
        services.TryAddSingleton<DevDataReloader>();
        if (!services.Any(static d => d.ServiceType == typeof(IStartupFilter) &&
                                      d.ImplementationType == typeof(DevToolsStartupFilter)))
            services.Insert(0, ServiceDescriptor.Transient<IStartupFilter, DevToolsStartupFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, BevelDevToolsLogger>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, DevFileWatcherHostedService>());
        services.AddBevelDevToolsPanel<BuildPanel>();
        services.AddBevelDevToolsPanel<RoutesPanel>();
        services.AddBevelDevToolsPanel<DataPanel>();
        services.AddBevelDevToolsPanel<ConfigPanel>();
        services.AddBevelDevToolsPanel<LastExportPanel>();
        services.AddBevelDevToolsPanel<DiagnosticsPanel>();
        // Records the last export for the dev tools; runs first, never fails an export.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBevelExportStep, LastExportSummaryStep>());
    }

    private static void RegisterGeneratedDataFromAssembly(IServiceCollection services, Assembly assembly)
    {
        if (assembly.GetCustomAttribute<BevelDataStatsAttribute>() is { } statsAttr &&
            !string.IsNullOrWhiteSpace(statsAttr.Json))
        {
            services.AddSingleton(new BevelDataBuildStats(statsAttr.Json, assembly.FullName ?? ""));
        }

        var attributes = assembly.GetCustomAttributes<BevelDataRegistrationAttribute>();
        foreach (var attr in attributes)
        {
            if (!string.IsNullOrWhiteSpace(attr.Environment))
                services.AddSingleton(new BevelDataBuildEnvironment(attr.Environment));
            services.TryAddSingleton(attr.ImplementationType);
            services.TryAddSingleton(attr.InterfaceType, sp => sp.GetRequiredService(attr.ImplementationType));
            services.AddSingleton(new BevelRegisteredDataSource(assembly, attr.InterfaceType, attr.ImplementationType));
            // Data.Build as its own service. Only when the generated class carries build info (older generated code does not).
            if (typeof(IBevelBuildInfoSource).IsAssignableFrom(attr.ImplementationType))
                services.TryAddSingleton(sp => ((IBevelBuildInfoSource)sp.GetRequiredService(attr.ImplementationType)).BuildInfo);
        }
    }
}
