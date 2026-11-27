using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Strop;

/// <summary>Resolved export-mode request (flag/env/option).</summary>
internal readonly record struct StropExportRequest(bool Enabled, string? OutputDirectory);

internal static class StropExportMode
{
    public static bool TryParse(string[] args, Func<string, string?> getEnv, out string? outputDirectory)
    {
        outputDirectory = null;
        var hasBuildFlag = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (string.Equals(arg, "--strop-build", StringComparison.OrdinalIgnoreCase))
            {
                hasBuildFlag = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                {
                    outputDirectory = args[i + 1];
                    i++;
                }
            }
            else if (arg.StartsWith("--strop-build=", StringComparison.OrdinalIgnoreCase))
            {
                hasBuildFlag = true;
                outputDirectory = arg["--strop-build=".Length..];
            }
            else if (string.Equals(arg, "--strop-out", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                outputDirectory = args[i + 1];
                i++;
            }
            else if (arg.StartsWith("--strop-out=", StringComparison.OrdinalIgnoreCase))
            {
                outputDirectory = arg["--strop-out=".Length..];
            }
        }

        if (!hasBuildFlag)
        {
            var env = getEnv("STROP_BUILD");
            if (string.Equals(env, "true", StringComparison.OrdinalIgnoreCase) || env == "1")
            {
                hasBuildFlag = true;
                outputDirectory ??= getEnv("STROP_OUT");
            }
        }

        return hasBuildFlag;
    }

    public static StropExportRequest Resolve(StropOptions options, string[] args, Func<string, string?> getEnv)
    {
        var detected = TryParse(args, getEnv, out var dir);
        var enabled = options.ExportOnStart ?? detected;
        return new StropExportRequest(enabled, options.ExportOutputPath ?? dir);
    }

    /// <summary>
    ///     Registers the lazy export-mode machinery. Export mode itself is decided lazily (at service resolution / host start)
    ///     from <see cref="StropOptions" /> + args/env, so the user's configure callback is never invoked early.
    /// </summary>
    public static void Register(IServiceCollection services)
    {
        services.TryAddSingleton<StropExportRequestProvider>();
        if (!services.Any(d =>
                d.ServiceType == typeof(IHostedService) &&
                d.ImplementationFactory?.Target is StropExportHostedServiceFactory))
            services.Insert(0, ServiceDescriptor.Singleton(new StropExportHostedServiceFactory().Create));

        DecorateServer(services);
    }

    /// <summary>
    ///     Wraps the currently-last <see cref="IServer" /> registration so that, in export mode, a no-op server is resolved
    ///     instead (and the original, e.g. Kestrel, is never constructed). Idempotent.
    /// </summary>
    public static void DecorateServer(IServiceCollection services)
    {
        var last = services.LastOrDefault(d => d.ServiceType == typeof(IServer));
        if (last is null || last.IsKeyedService || last.ImplementationFactory?.Target is StropServerFactory) return;

        var factory = new StropServerFactory(last);
        var index = services.IndexOf(last);
        services[index] = ServiceDescriptor.Describe(typeof(IServer), factory.Create, last.Lifetime);
    }

    private sealed class StropServerFactory(ServiceDescriptor inner)
    {
        public object Create(IServiceProvider sp)
        {
            if (sp.GetRequiredService<StropExportRequestProvider>().Request.Enabled) return new StropNoopServer();

            if (inner.ImplementationInstance is not null) return inner.ImplementationInstance;
            if (inner.ImplementationFactory is not null) return inner.ImplementationFactory(sp);
            return ActivatorUtilities.CreateInstance(sp, inner.ImplementationType!);
        }
    }

    private sealed class StropExportHostedServiceFactory
    {
        public IHostedService Create(IServiceProvider sp)
        {
            return ActivatorUtilities.CreateInstance<StropExportHostedService>(sp);
        }
    }
}

/// <summary>Lazily resolves whether export mode is on, from options + process args/env.</summary>
internal sealed class StropExportRequestProvider(IOptions<StropOptions> options)
{
    private StropExportRequest? _request;

    public StropExportRequest Request => _request ??= StropExportMode.Resolve(
        options.Value,
        Environment.GetCommandLineArgs().Skip(1).ToArray(),
        Environment.GetEnvironmentVariable);
}

/// <summary>Server that binds nothing; used in export mode so no ports are opened.</summary>
internal sealed class StropNoopServer : IServer
{
    public StropNoopServer()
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

internal sealed class StropExportHostedService : IHostedLifecycleService
{
    private readonly ILogger<StropExportHostedService> _logger;
    private readonly StropExportRequestProvider _request;
    private readonly IServiceProvider _services;

    public StropExportHostedService(
        IServiceProvider services,
        StropExportRequestProvider request,
        ILogger<StropExportHostedService> logger)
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
        if (server is not StropNoopServer)
        {
            Environment.ExitCode = 1;
            throw new InvalidOperationException(
                $"Strop export mode requires no real server, but IServer resolved to '{server.GetType().FullName}'. " +
                "Use builder.AddStrop() (WebApplicationBuilder overload) so the no-op server is applied last, " +
                "or register your server before calling services.AddStrop().");
        }

        var lifetime = _services.GetRequiredService<IHostApplicationLifetime>();
        try
        {
            // The exporter logs the single summary line.
            await _services.GetRequiredService<StropStaticExporter>()
                .ExportAsync(request.OutputDirectory, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Strop static export failed.");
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
