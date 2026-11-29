using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>Resolved export-mode request (flag/env/option).</summary>
internal readonly record struct BevelExportRequest(bool Enabled, string? OutputDirectory);

internal static class BevelExportMode
{
    public static bool TryParse(string[] args, Func<string, string?> getEnv, out string? outputDirectory)
    {
        outputDirectory = null;
        var hasBuildFlag = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--bevel-build", StringComparison.OrdinalIgnoreCase))
            {
                hasBuildFlag = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    outputDirectory = args[i + 1];
                    i++;
                }
            }
            else if (arg.StartsWith("--bevel-build=", StringComparison.OrdinalIgnoreCase))
            {
                hasBuildFlag = true;
                outputDirectory = arg["--bevel-build=".Length..];
            }
            else if (string.Equals(arg, "--bevel-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                outputDirectory = args[i + 1];
                i++;
            }
            else if (arg.StartsWith("--bevel-out=", StringComparison.OrdinalIgnoreCase))
            {
                outputDirectory = arg["--bevel-out=".Length..];
            }
        }

        if (!hasBuildFlag)
        {
            var env = getEnv("BEVEL_BUILD");
            if (string.Equals(env, "true", StringComparison.OrdinalIgnoreCase) || env == "1")
            {
                hasBuildFlag = true;
                outputDirectory ??= getEnv("BEVEL_OUT");
            }
        }

        return hasBuildFlag;
    }

    public static BevelExportRequest Resolve(BevelOptions options, string[] args, Func<string, string?> getEnv)
    {
        var detected = TryParse(args, getEnv, out var dir);
        var enabled = options.ExportOnStart ?? detected;
        return new BevelExportRequest(enabled, options.ExportOutputPath ?? dir);
    }

    /// <summary>
    ///     Registers the lazy export-mode machinery. Export mode itself is decided lazily (at service resolution / host start)
    ///     from <see cref="BevelOptions" /> + args/env, so the user's configure callback is never invoked early.
    /// </summary>
    public static void Register(IServiceCollection services)
    {
        services.TryAddSingleton<BevelExportRequestProvider>();
        // In export mode the host stops right after the export. Console lifetime messages ("Application started",
        // "Application is shutting down...") would only confuse, and they print in the wrong order.
        services.AddOptions<ConsoleLifetimeOptions>().Configure<BevelExportRequestProvider>((o, provider) =>
        {
            if (provider.Request.Enabled) o.SuppressStatusMessages = true;
        });
        if (!services.Any(d =>
                d.ServiceType == typeof(IHostedService) &&
                d.ImplementationFactory?.Target is BevelExportHostedServiceFactory))
            services.Insert(0, ServiceDescriptor.Singleton(new BevelExportHostedServiceFactory().Create));

        DecorateServer(services);
    }

    /// <summary>
    ///     Wraps the currently-last <see cref="IServer" /> registration so that, in export mode, a no-op server is resolved
    ///     instead (and the original, e.g. Kestrel, is never constructed). Idempotent.
    /// </summary>
    public static void DecorateServer(IServiceCollection services)
    {
        var last = services.LastOrDefault(d => d.ServiceType == typeof(IServer));
        if (last is null || last.IsKeyedService || last.ImplementationFactory?.Target is BevelServerFactory) return;

        var factory = new BevelServerFactory(last);
        var index = services.IndexOf(last);
        services[index] = ServiceDescriptor.Describe(typeof(IServer), factory.Create, last.Lifetime);
    }

    private sealed class BevelServerFactory(ServiceDescriptor inner)
    {
        public object Create(IServiceProvider sp)
        {
            if (sp.GetRequiredService<BevelExportRequestProvider>().Request.Enabled) return new BevelNoopServer();

            if (inner.ImplementationInstance is not null) return inner.ImplementationInstance;
            if (inner.ImplementationFactory is not null) return inner.ImplementationFactory(sp);
            return ActivatorUtilities.CreateInstance(sp, inner.ImplementationType!);
        }
    }

    private sealed class BevelExportHostedServiceFactory
    {
        public IHostedService Create(IServiceProvider sp)
        {
            return ActivatorUtilities.CreateInstance<BevelExportHostedService>(sp);
        }
    }
}

/// <summary>Lazily resolves whether export mode is on, from options + process args/env.</summary>
internal sealed class BevelExportRequestProvider(IOptions<BevelOptions> options)
{
    private BevelExportRequest? _request;

    public BevelExportRequest Request => _request ??= BevelExportMode.Resolve(
        options.Value,
        Environment.GetCommandLineArgs().Skip(1).ToArray(),
        Environment.GetEnvironmentVariable);
}

/// <summary>Server that binds nothing; used in export mode so no ports are opened.</summary>
internal sealed class BevelNoopServer : IServer
{
    public BevelNoopServer()
    {
        var features = new FeatureCollection();
        features.Set<IServerAddressesFeature>(new ServerAddressesFeature());
        Features = features;
    }

    public IFeatureCollection Features { get; }

    public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken)
        where TContext : notnull
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public void Dispose()
    {
    }

    private sealed class ServerAddressesFeature : IServerAddressesFeature
    {
        public ICollection<string> Addresses { get; } = new List<string>();
        public bool PreferHostingUrls { get; set; }
    }
}

internal sealed class BevelExportHostedService : IHostedLifecycleService
{
    private readonly ILogger<BevelExportHostedService> _logger;
    private readonly BevelExportRequestProvider _request;
    private readonly IServiceProvider _services;

    public BevelExportHostedService(
        IServiceProvider services,
        BevelExportRequestProvider request,
        ILogger<BevelExportHostedService> logger)
    {
        _services = services;
        _request = request;
        _logger = logger;
    }

    public async Task StartingAsync(CancellationToken cancellationToken)
    {
        var request = _request.Request;
        if (!request.Enabled) return;

        // Safety net: never let a real server bind ports in export mode.
        var server = _services.GetRequiredService<IServer>();
        if (server is not BevelNoopServer)
        {
            Environment.ExitCode = 1;
            throw new InvalidOperationException(
                $"Bevel export mode requires no real server, but IServer resolved to '{server.GetType().FullName}'. " +
                "Use builder.AddBevel() (WebApplicationBuilder overload) so the no-op server is applied last, " +
                "or register your server before calling services.AddBevel().");
        }

        var lifetime = _services.GetRequiredService<IHostApplicationLifetime>();
        try
        {
            // The exporter logs the summary line and, when LogStats is on, the stats table.
            await _services.GetRequiredService<BevelStaticExporter>()
                .ExportAsync(request.OutputDirectory, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Bevel static export failed.");
            Environment.ExitCode = 1;
        }
        finally
        {
            lifetime.StopApplication();
        }
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StartedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task StoppedAsync(CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
