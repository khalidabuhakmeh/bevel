using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Strop.Prebuild;

/// <summary>
///     Build-time equivalent of the app's host: configuration (mirroring WebApplication.CreateBuilder),
///     environment name, and a DI container composed from the project's <see cref="IStropDataStartup" />.
/// </summary>
internal sealed class StropBuildHost : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    private StropBuildHost(ServiceProvider provider, IConfiguration configuration, string environmentName)
    {
        _provider = provider;
        Configuration = configuration;
        EnvironmentName = environmentName;
    }

    public IConfiguration Configuration { get; }
    public string EnvironmentName { get; }
    public IServiceProvider Services => _provider;

    public ValueTask DisposeAsync()
    {
        return _provider.DisposeAsync();
    }

    /// <summary>ASPNETCORE_ENVIRONMENT, then DOTNET_ENVIRONMENT, then the MSBuild StropEnvironment value, then Production.</summary>
    public static string ResolveEnvironmentName(string? fallback)
    {
        return NonEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"))
               ?? NonEmpty(Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT"))
               ?? NonEmpty(fallback)
               ?? "Production";
    }

    private static string? NonEmpty(string? v)
    {
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    public static string UserSecretsPath(string userSecretsId, string? root = null)
    {
        root ??= OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetEnvironmentVariable("APPDATA") ?? "", "Microsoft", "UserSecrets")
            : Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "", ".microsoft", "usersecrets");
        return Path.Combine(root, userSecretsId, "secrets.json");
    }

    public static IConfigurationRoot BuildConfiguration(string projectDir, string environmentName,
        string? userSecretsId, string? userSecretsRoot)
    {
        var builder = new ConfigurationBuilder();
        var files = new PhysicalFileProvider(projectDir);
        builder.AddJsonFile(files, "appsettings.json", true, false);
        builder.AddJsonFile(files, $"appsettings.{environmentName}.json", true, false);

        // Same rule as the default host: user secrets only apply in Development.
        if (!string.IsNullOrWhiteSpace(userSecretsId)
            && string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase))
        {
            var secrets = UserSecretsPath(userSecretsId, userSecretsRoot);
            var dir = Path.GetDirectoryName(secrets)!;
            if (File.Exists(secrets)) builder.AddJsonFile(new PhysicalFileProvider(dir), "secrets.json", true, false);
        }

        builder.AddEnvironmentVariables();
        return builder.Build();
    }

    /// <summary>
    ///     Discovers the startup in <paramref name="assembly" /> (errors are added to <paramref name="errors" />)
    ///     and builds the provider. Returns null when errors were recorded.
    /// </summary>
    public static StropBuildHost? Create(
        Assembly assembly,
        CSharpCompilation compilation,
        PrebuildOptions options,
        string projectDir,
        StropLoadContext loadContext,
        IConfiguration configuration,
        string environmentName,
        List<StropDiagnostic> errors)
    {
        StropDiagnostic Diag(string id, string message, Type? at)
        {
            var loc = PrebuildEngine.Locate(compilation, at);
            return loc is { } l && l.File is not null
                ? new StropDiagnostic(id, true, message, l.File, l.Line, l.Col)
                : new StropDiagnostic(id, true, message);
        }

        var startups = assembly.GetTypes()
            .Where(static t => !t.IsAbstract && !t.IsInterface && typeof(IStropDataStartup).IsAssignableFrom(t))
            .OrderBy(static t => t.FullName, StringComparer.Ordinal)
            .ToList();

        if (startups.Count > 1)
        {
            errors.Add(Diag("STROP040",
                $"Multiple IStropDataStartup implementations found: {string.Join(", ", startups.Select(static t => t.FullName))}. A project may declare only one; " +
                "compose registrations in a single startup.", startups[0]));
            return null;
        }

        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddSingleton<IHostEnvironment>(new StropBuildEnvironment(environmentName, projectDir));
        services.AddSingleton(loadContext);
        services.AddLogging(b =>
        {
            b.SetMinimumLevel(LogLevel.Information);
            b.AddProvider(new PrebuildLoggerProvider());
        });

        if (startups.Count == 1)
        {
            var type = startups[0];
            if (type.GetConstructor(Type.EmptyTypes) is null)
            {
                errors.Add(Diag("STROP041",
                    $"IStropDataStartup '{type.FullName}' must have a public parameterless constructor.", type));
                return null;
            }

            try
            {
                var startup = (IStropDataStartup)Activator.CreateInstance(type)!;
                startup.ConfigureServices(services, configuration);
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
                errors.Add(Diag("STROP042",
                    $"IStropDataStartup '{type.FullName}' threw {inner.GetType().Name} in ConfigureServices: {inner.Message}",
                    type));
                return null;
            }
        }

        try
        {
            var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            return new StropBuildHost(provider, configuration, environmentName);
        }
        catch (Exception ex)
        {
            errors.Add(Diag("STROP042", $"Failed to build the build-time service provider: {ex.Message}",
                startups.Count == 1 ? startups[0] : null));
            return null;
        }
    }

    /// <summary>
    ///     Creates the loader in its own scope, checking constructor dependencies first so a missing registration
    ///     yields an actionable diagnostic. Returns null (and records an error) on failure.
    /// </summary>
    public (object Instance, AsyncServiceScope Scope)? CreateLoader(
        Type type, CSharpCompilation compilation, List<StropDiagnostic> errors,
        string kind = "Loader", string missingId = "STROP043", string failId = "STROP044", Type? locateAt = null)
    {
        StropDiagnostic Diag(string id, string message)
        {
            var loc = PrebuildEngine.Locate(compilation, locateAt ?? type);
            return loc is { } l && l.File is not null
                ? new StropDiagnostic(id, true, message, l.File, l.Line, l.Col)
                : new StropDiagnostic(id, true, message);
        }

        var isService = _provider.GetRequiredService<IServiceProviderIsService>();
        var ctors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        if (ctors.Length > 0)
        {
            var missing = ctors
                .Select(c => c.GetParameters()
                    .Where(p => !p.HasDefaultValue && !isService.IsService(p.ParameterType))
                    .ToList())
                .ToList();
            if (missing.All(static m => m.Count > 0))
            {
                var best = missing.OrderBy(static m => m.Count).First();
                foreach (var p in best)
                    errors.Add(Diag(missingId,
                        $"{kind} '{type.FullName}' requires a service of type '{p.ParameterType.FullName}' (constructor parameter '{p.Name}') " +
                        "that is not registered at build time. Register it in your IStropDataStartup.ConfigureServices " +
                        "(e.g. from the shared AddXxx method your Program.cs also calls); services configured only in Program.cs are not available at build time."));
                return null;
            }
        }

        var scope = _provider.CreateAsyncScope();
        try
        {
            var instance = ActivatorUtilities.CreateInstance(scope.ServiceProvider, type);
            return (instance, scope);
        }
        catch (Exception ex)
        {
            scope.Dispose();
            var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
            errors.Add(Diag(failId, $"Failed to create {kind.ToLowerInvariant()} '{type.FullName}': {inner.Message}"));
            return null;
        }
    }
}

internal sealed class StropBuildEnvironment(string environmentName, string contentRoot) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environmentName;
    public string ApplicationName { get; set; } = Path.GetFileName(contentRoot.TrimEnd(Path.DirectorySeparatorChar));
    public string ContentRootPath { get; set; } = contentRoot;
    public IFileProvider ContentRootFileProvider { get; set; } = new PhysicalFileProvider(contentRoot);
}

internal sealed class PrebuildLoggerProvider : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName)
    {
        return new PrebuildLogger(categoryName);
    }

    public void Dispose()
    {
    }

    private sealed class PrebuildLogger(string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel is >= LogLevel.Information and not LogLevel.None;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            var message = formatter(state, exception) +
                          (exception is null ? "" : $" ({exception.GetType().Name}: {exception.Message})");
            message = message.ReplaceLineEndings(" ");
            switch (logLevel)
            {
                case LogLevel.Warning:
                    Console.WriteLine($"Strop.Prebuild: warning STROPLOG: [{category}] {message}");
                    break;
                case >= LogLevel.Error:
                    Console.Error.WriteLine($"Strop.Prebuild: error STROPLOG: [{category}] {message}");
                    break;
                default:
                    Console.WriteLine($"Strop.Prebuild: [{category}] {message}");
                    break;
            }
        }
    }
}
