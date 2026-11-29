using Microsoft.Data.Sqlite;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

public sealed class BuildTimeServicesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-di-tests-{Guid.NewGuid():N}");

    public BuildTimeServicesTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private Task Write(string rel, string text)
    {
        var p = Path.Combine(_dir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        return File.WriteAllTextAsync(p, text, Ct);
    }

    private async Task<PrebuildResult> RunAsync(string code, string? environment = null, string? secretsId = null,
        string? secretsRoot = null)
    {
        var file = Path.Combine(_dir, "Data", "Code.cs");
        await File.WriteAllTextAsync(file, code, Ct);
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj", "Bevel"),
            RootNamespace = "Di",
            SourceFiles = [file],
            EnvironmentName = environment,
            UserSecretsId = secretsId,
            UserSecretsRoot = secretsRoot
        }, Ct);
    }

    private async Task<string> GeneratedAsync(PrebuildResult r)
    {
        return await SnapshotCompileHarness.ReadGeneratedAsync(r.GeneratedFilePath, Ct);
    }

    // A loader that outputs one string built from configuration.
    private static string ConfigLoader(string key)
    {
        return $$"""
                 namespace Di;
                 public sealed class L(BevelLoadContext ctx) : IBevelDataLoader<string>
                 {
                     public string Name => "Value";
                     public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                         => Task.FromResult($"{ctx.EnvironmentName}|{ctx.Configuration["{{key}}"]}");
                 }
                 """;
    }

    [Fact]
    public async Task StartupRegistrations_AreInjectedIntoLoaders()
    {
        var r = await RunAsync("""
                               using Microsoft.Extensions.Configuration;
                               using Microsoft.Extensions.DependencyInjection;
                               namespace Di;
                               public interface IGreeter { string Greet(string n); }
                               public sealed class Greeter : IGreeter { public string Greet(string n) => "hello " + n; }
                               public sealed class Startup : IBevelDataStartup
                               {
                                   public void ConfigureServices(IServiceCollection s, IConfiguration c) => s.AddSingleton<IGreeter, Greeter>();
                               }
                               public sealed class L(IGreeter g) : IBevelDataLoader<string>
                               {
                                   public string Name => "Value";
                                   public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default) => Task.FromResult(g.Greet("bevel"));
                               }
                               """);
        Assert.Contains("hello bevel", await GeneratedAsync(r));
    }

    [Fact]
    public async Task ParameterlessLoaders_StillWork_WithoutStartup()
    {
        var r = await RunAsync("""
                               namespace Di;
                               public sealed class L : IBevelDataLoader<string>
                               {
                                   public string Name => "Value";
                                   public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default) => Task.FromResult("plain");
                               }
                               """);
        Assert.Contains("plain", await GeneratedAsync(r));
    }

    [Fact]
    public async Task Options_AreBoundFromAppsettings()
    {
        await Write("appsettings.json", """{"Blog":{"WordsPerMinute":100}}""");
        var r = await RunAsync("""
                               using Microsoft.Extensions.Configuration;
                               using Microsoft.Extensions.DependencyInjection;
                               using Microsoft.Extensions.Options;
                               namespace Di;
                               public sealed class BlogOptions { public int WordsPerMinute { get; set; } }
                               public sealed class Startup : IBevelDataStartup
                               {
                                   public void ConfigureServices(IServiceCollection s, IConfiguration c) => s.Configure<BlogOptions>(c.GetSection("Blog"));
                               }
                               public sealed class L(IOptions<BlogOptions> o) : IBevelDataLoader<int>
                               {
                                   public string Name => "Wpm";
                                   public Task<int> LoadAsync(BevelLoadContext context, CancellationToken ct = default) => Task.FromResult(o.Value.WordsPerMinute);
                               }
                               """);
        Assert.Contains("100", await GeneratedAsync(r));
    }

    [Fact]
    public async Task EnvironmentSpecificAppsettings_Override_UsingEnvironmentArg()
    {
        await Write("appsettings.json", """{"K":"base"}""");
        await Write("appsettings.Staging.json", """{"K":"staging"}""");
        var r = await RunAsync(ConfigLoader("K"), "Staging");
        Assert.Contains("Staging|staging", await GeneratedAsync(r));

        var r2 = await RunAsync(ConfigLoader("K"), "Production");
        Assert.Contains("Production|base", await GeneratedAsync(r2));
    }

    [Fact]
    public async Task EnvironmentVariables_OverrideAppsettings()
    {
        var key = $"BEVEL_TEST_{Guid.NewGuid():N}";
        await Write("appsettings.json", $$"""{"{{key}}":"file"}""");
        Environment.SetEnvironmentVariable(key, "env");
        try
        {
            var r = await RunAsync(ConfigLoader(key), "Production");
            Assert.Contains("|env", await GeneratedAsync(r));
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
    }

    [Fact]
    public async Task UserSecrets_AreLoaded_InDevelopment_FromInjectedRoot()
    {
        var root = Path.Combine(_dir, "secrets-root");
        Directory.CreateDirectory(Path.Combine(root, "my-id"));
        await File.WriteAllTextAsync(Path.Combine(root, "my-id", "secrets.json"), """{"Db":{"Password":"s3cret"}}""",
            Ct);
        await Write("appsettings.json", """{"Db":{"Password":"public"}}""");

        var dev = await RunAsync(ConfigLoader("Db:Password"), "Development", "my-id", root);
        Assert.Contains("Development|s3cret", await GeneratedAsync(dev));

        var prod = await RunAsync(ConfigLoader("Db:Password"), "Production", "my-id", root);
        Assert.Contains("Production|public", await GeneratedAsync(prod));
    }

    [Fact]
    public async Task ScopedServices_AreDisposed_AfterEachLoader()
    {
        var log = Path.Combine(_dir, "log.txt").Replace("\\", "/");
        await RunAsync($$"""
                         using Microsoft.Extensions.Configuration;
                         using Microsoft.Extensions.DependencyInjection;
                         namespace Di;
                         public sealed class Probe : IDisposable
                         {
                             public void Dispose() => File.AppendAllText("{{log}}", "dispose\n");
                         }
                         public sealed class Startup : IBevelDataStartup
                         {
                             public void ConfigureServices(IServiceCollection s, IConfiguration c) => s.AddScoped<Probe>();
                         }
                         [LoadOrder(1)]
                         public sealed class A(Probe p) : IBevelDataLoader<string>
                         {
                             public string Name => "A";
                             public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                             { File.AppendAllText("{{log}}", "A\n"); return Task.FromResult("a"); }
                         }
                         [LoadOrder(2)]
                         public sealed class B(Probe p) : IBevelDataLoader<string>
                         {
                             public string Name => "B";
                             public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                             { File.AppendAllText("{{log}}", "B\n"); return Task.FromResult("b"); }
                         }
                         """);
        Assert.Equal(["A", "dispose", "B", "dispose"], File.ReadAllLines(log));
    }

    [Fact]
    public async Task MissingDependency_ReportsLoaderParameterAndHint()
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync("""
            namespace Di;
            public interface IShopDb { }
            public sealed class L(IShopDb db) : IBevelDataLoader<string>
            {
                public string Name => "Value";
                public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default) => Task.FromResult("x");
            }
            """));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL043", d.Id);
        Assert.Contains("Di.L", d.Message);
        Assert.Contains("Di.IShopDb", d.Message);
        Assert.Contains("IBevelDataStartup", d.Message);
        Assert.EndsWith("Code.cs", d.File);
        Assert.True(d.Line > 0);
    }

    [Fact]
    public async Task MultipleStartups_AreAnError_ListingThem()
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync("""
            using Microsoft.Extensions.Configuration;
            using Microsoft.Extensions.DependencyInjection;
            namespace Di;
            public sealed class S1 : IBevelDataStartup { public void ConfigureServices(IServiceCollection s, IConfiguration c) { } }
            public sealed class S2 : IBevelDataStartup { public void ConfigureServices(IServiceCollection s, IConfiguration c) { } }
            """));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL040", d.Id);
        Assert.Contains("Di.S1", d.Message);
        Assert.Contains("Di.S2", d.Message);
    }

    [Fact]
    public async Task StartupThrowing_IsReportedWithLocation()
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync("""
            using Microsoft.Extensions.Configuration;
            using Microsoft.Extensions.DependencyInjection;
            namespace Di;
            public sealed class S : IBevelDataStartup { public void ConfigureServices(IServiceCollection s, IConfiguration c) => throw new InvalidOperationException("boom"); }
            """));
        var d = Assert.Single(ex.Diagnostics);
        Assert.Equal("BEVEL042", d.Id);
        Assert.Contains("boom", d.Message);
        Assert.NotNull(d.File);
    }

    [Fact]
    public async Task StartupWithoutParameterlessCtor_IsAnError()
    {
        var ex = await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync("""
            using Microsoft.Extensions.Configuration;
            using Microsoft.Extensions.DependencyInjection;
            namespace Di;
            public sealed class S(int x) : IBevelDataStartup { public void ConfigureServices(IServiceCollection s, IConfiguration c) { } }
            """));
        Assert.Equal("BEVEL041", Assert.Single(ex.Diagnostics).Id);
    }

    [Fact]
    public async Task Loader_ReadsFromSqlite_ThroughInjectedConnection()
    {
        var db = Path.Combine(_dir, "shop.db");
        await using (var conn = new SqliteConnection($"Data Source={db}"))
        {
            await conn.OpenAsync(Ct);
            var cmd = conn.CreateCommand();
            cmd.CommandText = "create table Items(Name text); insert into Items values ('apple'),('pear');";
            await cmd.ExecuteNonQueryAsync(Ct);
        }

        await Write("appsettings.json",
            "{\"ConnectionStrings\":{\"Shop\":\"Data Source=" + db.Replace("\\", "/") + ";Pooling=False\"}}");
        var r = await RunAsync("""
                               using Microsoft.Data.Sqlite;
                               using Microsoft.Extensions.Configuration;
                               using Microsoft.Extensions.DependencyInjection;
                               namespace Di;
                               public sealed class Startup : IBevelDataStartup
                               {
                                   public void ConfigureServices(IServiceCollection s, IConfiguration c)
                                       => s.AddScoped(_ => new SqliteConnection(c.GetConnectionString("Shop")));
                               }
                               public sealed class L(SqliteConnection conn) : IBevelDataLoader<IReadOnlyList<string>>
                               {
                                   public string Name => "Items";
                                   public async Task<IReadOnlyList<string>> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                                   {
                                       await conn.OpenAsync(ct);
                                       var cmd = conn.CreateCommand();
                                       cmd.CommandText = "select Name from Items order by Name";
                                       var list = new List<string>();
                                       await using var rd = await cmd.ExecuteReaderAsync(ct);
                                       while (await rd.ReadAsync(ct)) list.Add(rd.GetString(0));
                                       return list;
                                   }
                               }
                               """);
        var code = await GeneratedAsync(r);
        Assert.Contains("apple", code);
        Assert.Contains("pear", code);
    }
}
