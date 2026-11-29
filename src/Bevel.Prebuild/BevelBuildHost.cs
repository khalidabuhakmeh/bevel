using System.Reflection;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bevel.Prebuild;

/// <summary>
///     Build-time equivalent of the app's host: configuration (mirroring WebApplication.CreateBuilder),
///     environment name, and a DI container composed from the project's <see cref="IBevelDataStartup" />.
/// </summary>
internal sealed class BevelBuildHost : IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    private BevelBuildHost(ServiceProvider provider, IConfiguration configuration, string environmentName)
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

    /// <summary>ASPNETCORE_ENVIRONMENT, then DOTNET_ENVIRONMENT, then the MSBuild BevelEnvironment value, then Production.</summary>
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
    public static BevelBuildHost? Create(
        Assembly assembly,
        CSharpCompilation compilation,
        PrebuildOptions options,
        string projectDir,
        BevelLoadContext loadContext,
        IConfiguration configuration,
        string environmentName,
        List<BevelDiagnostic> errors)
    {
        BevelDiagnostic Diag(string id, string message, Type? at)
        {
            var loc = PrebuildEngine.Locate(compilation, at);
            return loc is { } l && l.File is not null
                ? new BevelDiagnostic(id, true, message, l.File, l.Line, l.Col)
                : new BevelDiagnostic(id, true, message);
        }

        var startups = assembly.GetTypes()
            .Where(static t => !t.IsAbstract && !t.IsInterface && typeof(IBevelDataStartup).IsAssignableFrom(t))
            .OrderBy(static t => t.FullName, StringComparer.Ordinal)
            .ToList();

        if (startups.Count > 1)
        {
            errors.Add(Diag("BEVEL040",
                $"Multiple IBevelDataStartup implementations found: {string.Join(", ", startups.Select(static t => t.FullName))}. A project may declare only one; " +
                "compose registrations in a single startup.", startups[0]));
            return null;
        }

        var services = new ServiceCollection();
        services.AddSingleton(configuration);
        services.AddSingleton<IHostEnvironment>(new BevelBuildEnvironment(environmentName, projectDir));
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
                errors.Add(Diag("BEVEL041",
                    $"IBevelDataStartup '{type.FullName}' must have a public parameterless constructor.", type));
                return null;
            }

            try
            {
                var startup = (IBevelDataStartup)Activator.CreateInstance(type)!;
                startup.ConfigureServices(services, configuration);
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
                errors.Add(Diag("BEVEL042",
                    $"IBevelDataStartup '{type.FullName}' threw {inner.GetType().Name} in ConfigureServices: {inner.Message}",
                    type));
                return null;
            }
        }

        // Format readers declared in Data/ register themselves; ones a startup already registered keep their options.
        foreach (var readerType in BevelFormatExtensions.DiscoverReaders(assembly))
            services.AddDiscoveredReader(readerType);

        try
        {
            var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            try
            {
                // Resolve once so a bad or clashing reader fails the build here, with a location, not in a dataset.
                provider.GetService<BevelFormatRegistry>();
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
                var id = inner is GroupException g ? g.Id : "BEVEL100";
                errors.Add(Diag(id, inner.Message, null));
                return null;
            }

            return new BevelBuildHost(provider, configuration, environmentName);
        }
        catch (Exception ex)
        {
            errors.Add(Diag("BEVEL042", $"Failed to build the build-time service provider: {ex.Message}",
                startups.Count == 1 ? startups[0] : null));
            return null;
        }
    }

    /// <summary>
    ///     Creates the loader in its own scope, checking constructor dependencies first so a missing registration
    ///     yields an actionable diagnostic. Returns null (and records an error) on failure.
    /// </summary>
    public (object Instance, AsyncServiceScope Scope)? CreateLoader(
        Type type, CSharpCompilation compilation, List<BevelDiagnostic> errors,
        string kind = "Loader", string missingId = "BEVEL043", string failId = "BEVEL044", Type? locateAt = null)
    {
        BevelDiagnostic Diag(string id, string message)
        {
            var loc = PrebuildEngine.Locate(compilation, locateAt ?? type);
            return loc is { } l && l.File is not null
                ? new BevelDiagnostic(id, true, message, l.File, l.Line, l.Col)
                : new BevelDiagnostic(id, true, message);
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
                        "that is not registered at build time. Register it in your IBevelDataStartup.ConfigureServices " +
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

internal sealed class BevelBuildEnvironment(string environmentName, string contentRoot) : IHostEnvironment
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
                    Console.WriteLine($"Bevel.Prebuild: warning BEVELLOG: [{category}] {message}");
                    break;
                case >= LogLevel.Error:
                    Console.Error.WriteLine($"Bevel.Prebuild: error BEVELLOG: [{category}] {message}");
                    break;
                default:
                    Console.WriteLine($"Bevel.Prebuild: [{category}] {message}");
                    break;
            }
        }
    }
}
