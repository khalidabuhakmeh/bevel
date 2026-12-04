using Microsoft.Extensions.DependencyInjection;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using Bevel.Pagefind.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Tests;

public sealed class PagefindResolverTests : IDisposable
{
    private const string Version = "1.7.0";
    private static readonly byte[] BinaryBytes = "#!/bin/sh\necho pagefind 1.7.0\n"u8.ToArray();

    private readonly string _cache = Directory.CreateTempSubdirectory("bevel-pf-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_cache, true); } catch (IOException) { }
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------

    private sealed class FakeEnv(Dictionary<string, string>? vars = null, string? rid = "osx-arm64", string? cache = null) : IPagefindEnvironment
    {
        public Dictionary<string, string> Vars { get; } = vars ?? [];
        public string? Get(string name) => Vars.GetValueOrDefault(name);
        public string? Rid { get; } = rid;
        public string DefaultCacheDirectory { get; } = cache ?? Path.Combine(Path.GetTempPath(), "bevel-pf-default-unused");
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Requests { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Requests) Requests.Add(request.RequestUri!.ToString());
            await Task.Delay(30, cancellationToken);
            return respond(request);
        }
    }

    private sealed class CapturingLog : ILogger<PagefindBinaryResolver>
    {
        public List<(LogLevel Level, string Text)> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines) Lines.Add((logLevel, formatter(state, exception)));
        }
    }

    private static byte[] Archive(params (string Name, TarEntryType Type, byte[]? Content, string? Link)[] entries)
    {
        var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.SmallestSize, leaveOpen: true))
        using (var tar = new TarWriter(gz, TarEntryFormat.Ustar, leaveOpen: true))
        {
            foreach (var (name, type, content, link) in entries)
            {
                var e = new UstarTarEntry(type, name);
                if (link is not null) e.LinkName = link;
                if (content is not null) e.DataStream = new MemoryStream(content);
                tar.WriteEntry(e);
            }
        }

        return ms.ToArray();
    }

    private static byte[] GoodArchive(string name = "pagefind", byte[]? content = null) =>
        Archive((name, TarEntryType.RegularFile, content ?? BinaryBytes, null));

    private static string Hex(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static string AssetName(string version = Version) => PagefindAssets.AssetName(version, "osx-arm64");

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
    private static HttpResponseMessage Ok(string body) => Ok(System.Text.Encoding.UTF8.GetBytes(body));
    private static HttpResponseMessage Redirect(string to) => new(HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };

    private (PagefindBinaryResolver Resolver, Handler Handler, CapturingLog Log, FakeEnv Env) Make(
        byte[]? archive, Dictionary<string, string>? vars = null, Func<HttpRequestMessage, HttpResponseMessage>? respond = null, BevelPagefindOptions? options = null, string? rid = "osx-arm64")
    {
        var env = new FakeEnv(vars ?? [], rid);
        env.Vars.TryAdd("BEVEL_PAGEFIND_CACHE", _cache);
        env.Vars.TryAdd("BEVEL_PAGEFIND_VERSION", Version);
        var handler = new Handler(respond ?? (r => r.RequestUri!.AbsolutePath.EndsWith(".sha256") ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok(archive!)));
        var log = new CapturingLog();
        var resolver = new PagefindBinaryResolver(Options.Create(options ?? new BevelPagefindOptions()), log, env,
            new PagefindDownloader(() => new HttpClient(handler, disposeHandler: false)));
        return (resolver, handler, log, env);
    }

    private static async Task<BevelPagefindException> Fails(Func<Task> act) => await Assert.ThrowsAsync<BevelPagefindException>(act);

    private (PagefindBinaryResolver Resolver, Handler Handler, CapturingLog Log, FakeEnv Env) WithHash(byte[] archive, Func<HttpRequestMessage, HttpResponseMessage>? respond = null) =>
        Make(archive, new() { ["BEVEL_PAGEFIND_SHA256"] = Hex(archive) }, respond);

    // ---- platform & table ----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("osx", Architecture.Arm64, "osx-arm64")]
    [InlineData("osx", Architecture.X64, "osx-x64")]
    [InlineData("linux", Architecture.X64, "linux-x64")]
    [InlineData("linux", Architecture.Arm64, "linux-arm64")]
    [InlineData("win", Architecture.X64, "win-x64")]
    [InlineData("win", Architecture.Arm64, "win-arm64")]
    [InlineData("linux", Architecture.Arm, null)]
    [InlineData("linux", Architecture.X86, null)]
    [InlineData("freebsd", Architecture.X64, null)]
    public void Rid_mapping(string os, Architecture arch, string? expected) => Assert.Equal(expected, PagefindAssets.TryGetRid(os, arch));

    [Fact]
    public async Task Unsupported_platform_is_BEVEL111()
    {
        var (r, h, _, _) = Make(null, rid: null);
        Assert.Equal("BEVEL111", (await Fails(async () => await r.ResolveAsync(default))).Code);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public void Pinned_table_matches_findings()
    {
        Assert.Equal("1.6.0", PagefindAssets.PinnedVersion);
        var expected = new Dictionary<string, (string, string)>
        {
            ["osx-arm64"] = ("pagefind-v1.6.0-aarch64-apple-darwin.tar.gz", "43f17bec7ad55947f06c8f9689a1ac2c5d1ea7c96294bceaa3cc4e7152c1cf55"),
            ["osx-x64"] = ("pagefind-v1.6.0-x86_64-apple-darwin.tar.gz", "2459b1ab8b5d27375a4aedf856f1d6060e5508d18a769238d672c07eaca2fe96"),
            ["linux-x64"] = ("pagefind-v1.6.0-x86_64-unknown-linux-musl.tar.gz", "004d40c9a644c995dadc42b8031196c6f17e7a6dacf9a6c15c63286dd6ead5f2"),
            ["linux-arm64"] = ("pagefind-v1.6.0-aarch64-unknown-linux-musl.tar.gz", "ad286f25e3109a2c6c740bb46998f75e1eae93df41f64c4699f0c2bc8db101ce"),
            ["win-x64"] = ("pagefind-v1.6.0-x86_64-pc-windows-msvc.tar.gz", "11fc76e8efec23bae11b7100fbf596438b59cc6da2097cf63f3a8ced3802f270"),
            ["win-arm64"] = ("pagefind-v1.6.0-aarch64-pc-windows-msvc.tar.gz", "579c02beb9c98edc096b30bb226566847c5779b1c0f4b3071286603552e236a0"),
        };
        Assert.Equal(expected.Count, PagefindAssets.Pinned.Count);
        foreach (var (rid, (asset, hash)) in expected)
        {
            Assert.Equal(asset, PagefindAssets.AssetName("1.6.0", rid));
            Assert.Equal(hash, PagefindAssets.Pinned[rid].Sha256);
        }

        Assert.Equal("pagefind.exe", PagefindAssets.BinaryName("win-x64"));
        Assert.Equal("pagefind", PagefindAssets.BinaryName("linux-x64"));
    }

    // ---- download, verify, cache ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Download_verify_and_cache_happy_path()
    {
        var archive = GoodArchive();
        var (r, h, log, _) = WithHash(archive);
        await using var bin = await r.ResolveAsync(default);
        Assert.Equal(PagefindTrust.SuppliedHash, bin.Trust);
        Assert.Equal(Version, bin.Version);
        Assert.Equal(Path.Combine(_cache, Version, "osx-arm64", "pagefind"), bin.Path);
        Assert.Equal(BinaryBytes, await File.ReadAllBytesAsync(bin.Path));
        Assert.True(File.Exists(Path.Combine(Path.GetDirectoryName(bin.Path)!, "entry.json")));
        Assert.Single(h.Requests);
        Assert.Contains(h.Requests, u => u.StartsWith("https://github.com/Pagefind/pagefind/releases/download/v1.7.0/" + AssetName()));
        Assert.Contains(log.Lines, l => l.Text.Contains("BEVEL115") && l.Text.Contains("differs from the version Bevel.Pagefind is tested with (1.6.0)"));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(bin.Path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(bin.Path)!));
        }
    }

    [Fact]
    public async Task Checksum_mismatch_is_BEVEL112_and_nothing_cached()
    {
        var (r, _, _, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_SHA256"] = new string('a', 64) });
        Assert.Equal("BEVEL112", (await Fails(async () => await r.ResolveAsync(default))).Code);
        var dir = Path.Combine(_cache, Version, "osx-arm64");
        Assert.False(File.Exists(Path.Combine(dir, "pagefind")));
        Assert.False(File.Exists(Path.Combine(dir, "entry.json")));
    }

    [Fact]
    public async Task Cache_hit_does_not_download_and_reverifies()
    {
        var archive = GoodArchive();
        var (r, h, _, _) = WithHash(archive);
        await using (await r.ResolveAsync(default)) { }
        await using (await r.ResolveAsync(default)) { }
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Corrupted_binary_is_downloaded_again()
    {
        var archive = GoodArchive();
        var (r, h, _, _) = WithHash(archive);
        string path;
        await using (var b = await r.ResolveAsync(default)) path = b.Path;
        await File.WriteAllBytesAsync(path, "tampered"u8.ToArray());
        await using var again = await r.ResolveAsync(default);
        Assert.Equal(2, h.Requests.Count);
        Assert.Equal(BinaryBytes, await File.ReadAllBytesAsync(again.Path));
    }

    [Fact]
    public async Task Entry_with_weaker_trust_is_not_a_hit()
    {
        var archive = GoodArchive();
        // First run unverified, then the user supplies a hash: the unverified entry must not satisfy the stronger policy.
        var (unverified, h1, _, _) = Make(archive, new() { ["BEVEL_PAGEFIND_ALLOW_UNVERIFIED"] = "1" });
        await using (var b = await unverified.ResolveAsync(default)) Assert.Equal(PagefindTrust.Unverified, b.Trust);
        Assert.Contains(h1.Requests, u => u.EndsWith(".tar.gz"));

        var (strong, h2, _, _) = Make(archive, new() { ["BEVEL_PAGEFIND_SHA256"] = Hex(archive) });
        await using var s = await strong.ResolveAsync(default);
        Assert.Equal(PagefindTrust.SuppliedHash, s.Trust);
        Assert.Single(h2.Requests); // downloaded again
    }

    [Fact]
    public async Task Entry_whose_hash_differs_from_current_policy_is_not_a_hit()
    {
        var a1 = GoodArchive();
        var a2 = GoodArchive(content: "other binary"u8.ToArray());
        var (r1, _, _, _) = WithHash(a1);
        await using (await r1.ResolveAsync(default)) { }
        var (r2, h2, _, _) = WithHash(a2);
        await using var b = await r2.ResolveAsync(default);
        Assert.Single(h2.Requests);
        Assert.Equal("other binary"u8.ToArray(), await File.ReadAllBytesAsync(b.Path));
    }

    [Fact]
    public async Task Offline_with_empty_cache_is_BEVEL111_and_never_touches_network()
    {
        var (r, h, _, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_OFFLINE"] = "1", ["BEVEL_PAGEFIND_SHA256"] = Hex(GoodArchive()) });
        Assert.Equal("BEVEL111", (await Fails(async () => await r.ResolveAsync(default))).Code);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Offline_uses_verified_cache()
    {
        var archive = GoodArchive();
        var (online, _, _, _) = WithHash(archive);
        await using (await online.ResolveAsync(default)) { }
        var (r, h, _, _) = Make(archive, new() { ["BEVEL_PAGEFIND_SHA256"] = Hex(archive) }, options: new BevelPagefindOptions { Offline = true });
        await using var b = await r.ResolveAsync(default);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Offline_override_without_hash_is_BEVEL113_without_network()
    {
        var (r, h, _, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_OFFLINE"] = "true" });
        Assert.Equal("BEVEL113", (await Fails(async () => await r.ResolveAsync(default))).Code);
        Assert.Empty(h.Requests);
    }

    // ---- explicit path & precedence ------------------------------------------------------------------------------------------

    [Fact]
    public async Task Explicit_path_env_beats_option_and_is_not_cached_or_downloaded()
    {
        var exe = Path.Combine(_cache, "my-pagefind");
        await File.WriteAllTextAsync(exe, "x");
        var (r, h, log, _) = Make(null, new() { ["BEVEL_PAGEFIND_PATH"] = exe }, options: new BevelPagefindOptions { BinaryPath = "/nonexistent/other" });
        await using var b = await r.ResolveAsync(default);
        Assert.Equal(exe, b.Path);
        Assert.Equal(PagefindTrust.UserSupplied, b.Trust);
        Assert.Null(b.Version);
        Assert.Empty(h.Requests);
        Assert.Contains(log.Lines, l => l.Level == LogLevel.Information && l.Text.Contains("user-supplied binary, not verified"));
        Assert.False(Directory.Exists(Path.Combine(_cache, Version)));
    }

    [Fact]
    public async Task Explicit_option_path_used_and_missing_path_is_BEVEL111()
    {
        var exe = Path.Combine(_cache, "opt-pagefind");
        await File.WriteAllTextAsync(exe, "x");
        var (r, _, _, _) = Make(null, options: new BevelPagefindOptions { BinaryPath = exe });
        await using (var b = await r.ResolveAsync(default)) Assert.Equal(exe, b.Path);

        var (bad, _, _, _) = Make(null, options: new BevelPagefindOptions { BinaryPath = Path.Combine(_cache, "missing") });
        Assert.Equal("BEVEL111", (await Fails(async () => await bad.ResolveAsync(default))).Code);
    }

    [Fact]
    public async Task Env_beats_option_for_version_and_sha()
    {
        var archive = GoodArchive();
        var (r, h, _, _) = Make(archive, new() { ["BEVEL_PAGEFIND_VERSION"] = "1.7.0", ["BEVEL_PAGEFIND_SHA256"] = Hex(archive) },
            options: new BevelPagefindOptions { Version = "9.9.9", Sha256 = new string('b', 64) });
        await using var b = await r.ResolveAsync(default);
        Assert.Equal("1.7.0", b.Version);
        Assert.Contains("v1.7.0", h.Requests[0]);
    }

    [Fact]
    public async Task Option_version_and_sha_used_when_no_env()
    {
        var archive = GoodArchive();
        var env = new FakeEnv(new() { ["BEVEL_PAGEFIND_CACHE"] = _cache });
        var handler = new Handler(_ => Ok(archive));
        var r = new PagefindBinaryResolver(Options.Create(new BevelPagefindOptions { Version = "1.8.1", Sha256 = Hex(archive).ToUpperInvariant() }),
            new CapturingLog(), env, new PagefindDownloader(() => new HttpClient(handler, false)));
        await using var b = await r.ResolveAsync(default);
        Assert.Equal("1.8.1", b.Version);
        Assert.Equal(PagefindTrust.SuppliedHash, b.Trust);
    }

    [Theory]
    [InlineData("1.7")]
    [InlineData("1.7.0/../../x")]
    [InlineData("v1.7.0")]
    [InlineData("1.7.0-be ta")]
    public async Task Bad_version_from_env_is_rejected_before_any_request(string version)
    {
        var (r, h, _, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_VERSION"] = version });
        Assert.Equal("BEVEL117", (await Fails(async () => await r.ResolveAsync(default))).Code);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Bad_sha_from_env_is_rejected()
    {
        var (r, _, _, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_SHA256"] = "abc" });
        Assert.Equal("BEVEL117", (await Fails(async () => await r.ResolveAsync(default))).Code);
    }

    // ---- override policy -----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Override_without_hash_and_no_sidecar_is_BEVEL113()
    {
        var (r, _, _, _) = Make(GoodArchive());
        Assert.Equal("BEVEL113", (await Fails(async () => await r.ResolveAsync(default))).Code);
    }

    [Fact]
    public async Task Allow_unverified_logs_error_and_BEVEL115()
    {
        var (r, _, log, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_ALLOW_UNVERIFIED"] = "1" });
        await using var b = await r.ResolveAsync(default);
        Assert.Equal(PagefindTrust.Unverified, b.Trust);
        Assert.Contains(log.Lines, l => l.Level == LogLevel.Error && l.Text.Contains("BEVEL113"));
        Assert.Contains(log.Lines, l => l.Text.Contains("BEVEL115"));
    }

    [Fact]
    public async Task Supplied_hash_for_pinned_version_must_equal_embedded()
    {
        var (r, h, _, _) = Make(GoodArchive(), new() { ["BEVEL_PAGEFIND_VERSION"] = "1.6.0", ["BEVEL_PAGEFIND_SHA256"] = new string('c', 64) });
        Assert.Equal("BEVEL112", (await Fails(async () => await r.ResolveAsync(default))).Code);
        Assert.Empty(h.Requests);
    }

    [Fact]
    public async Task Pinned_version_ignores_sidecar_and_uses_embedded_hash()
    {
        var archive = GoodArchive();
        var (r, h, _, _) = Make(archive, new() { ["BEVEL_PAGEFIND_VERSION"] = "1.6.0" }, respond: req =>
            req.RequestUri!.AbsolutePath.EndsWith(".sha256") ? Ok($"{Hex(archive)}  {PagefindAssets.AssetName("1.6.0", "osx-arm64")}\n") : Ok(archive));
        var e = await Fails(async () => await r.ResolveAsync(default));
        Assert.Equal("BEVEL112", e.Code); // fake archive does not match the embedded hash, even though the sidecar "agrees"
        Assert.DoesNotContain(h.Requests, u => u.EndsWith(".sha256"));
    }

    [Theory]
    [InlineData("  ")]
    [InlineData(" *")]
    public async Task Publisher_sidecar_is_parsed_in_both_forms(string separator)
    {
        var archive = GoodArchive();
        var (r, _, log, _) = Make(archive, respond: req =>
            req.RequestUri!.AbsolutePath.EndsWith(".sha256") ? Ok($"{Hex(archive).ToUpperInvariant()}{separator}{AssetName()}\n") : Ok(archive));
        await using var b = await r.ResolveAsync(default);
        Assert.Equal(PagefindTrust.PublisherChecksum, b.Trust);
        Assert.Contains(log.Lines, l => l.Level == LogLevel.Warning && l.Text.Contains("publisher checksum") && l.Text.Contains("BEVEL115"));
    }

    [Fact]
    public async Task Publisher_sidecar_with_wrong_name_is_BEVEL113()
    {
        var archive = GoodArchive();
        var (r, _, _, _) = Make(archive, respond: req =>
            req.RequestUri!.AbsolutePath.EndsWith(".sha256") ? Ok($"{Hex(archive)}  some-other-file.tar.gz\n") : Ok(archive));
        Assert.Equal("BEVEL113", (await Fails(async () => await r.ResolveAsync(default))).Code);
    }

    [Fact]
    public async Task Publisher_hash_mismatch_is_BEVEL112()
    {
        var archive = GoodArchive();
        var (r, _, _, _) = Make(archive, respond: req =>
            req.RequestUri!.AbsolutePath.EndsWith(".sha256") ? Ok($"{new string('d', 64)}  {AssetName()}\n") : Ok(archive));
        Assert.Equal("BEVEL112", (await Fails(async () => await r.ResolveAsync(default))).Code);
    }

    [Theory]
    [InlineData("a b  name", "name", null)]
    [InlineData("", "name", null)]
    public void Sidecar_parse_rejects_garbage(string text, string name, string? expected) => Assert.Equal(expected, PagefindBinaryResolver.ParseSidecar(text, name));

    [Fact]
    public async Task Version_warning_logged_once_per_resolver()
    {
        var archive = GoodArchive();
        var (r, _, log, _) = WithHash(archive);
        await using (await r.ResolveAsync(default)) { }
        await using (await r.ResolveAsync(default)) { }
        Assert.Single(log.Lines, l => l.Level == LogLevel.Warning && l.Text.Contains("differs from the version"));
    }

    [Fact]
    public async Task Concurrent_resolves_download_once()
    {
        var archive = GoodArchive();
        var (r, h, _, _) = WithHash(archive);
        var results = await Task.WhenAll(r.ResolveAsync(default).AsTask(), r.ResolveAsync(default).AsTask());
        Assert.Equal(results[0].Path, results[1].Path);
        Assert.Single(h.Requests);
        foreach (var b in results) await b.DisposeAsync();
    }

    // ---- redirects & caps ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Redirect_to_allowed_host_is_followed()
    {
        var archive = GoodArchive();
        var (r, h, _, _) = WithHash(archive, req => req.RequestUri!.Host == "github.com"
            ? Redirect("https://release-assets.githubusercontent.com/github-production-release-asset/x")
            : Ok(archive));
        await using var b = await r.ResolveAsync(default);
        Assert.Equal(2, h.Requests.Count);
    }

    [Theory]
    [InlineData("https://evil.example.com/x")]
    [InlineData("http://release-assets.githubusercontent.com/x")]
    [InlineData("https://github.com.evil.com/x")]
    [InlineData("https://release-assets.githubusercontent.com:8443/x")]
    [InlineData("https://user@github.com/x")]
    public async Task Redirect_to_disallowed_target_fails_closed(string target)
    {
        var (r, h, _, _) = WithHash(GoodArchive(), _ => Redirect(target));
        var e = await Fails(async () => await r.ResolveAsync(default));
        Assert.Equal("BEVEL111", e.Code);
        Assert.Contains("BEVEL_PAGEFIND_PATH", e.Message);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Redirect_loop_beyond_five_fails()
    {
        var (r, h, _, _) = WithHash(GoodArchive(), _ => Redirect("https://github.com/loop"));
        Assert.Equal("BEVEL111", (await Fails(async () => await r.ResolveAsync(default))).Code);
        Assert.Equal(6, h.Requests.Count); // initial + 5 redirects
    }

    [Fact]
    public async Task Redirect_to_disallowed_host_is_rejected_hop_by_hop()
    {
        var h = new Handler(r => r.RequestUri!.Host == "github.com" ? Redirect("https://evil.example/x") : Ok(new byte[10]));
        var d = new PagefindDownloader(() => new HttpClient(h, false));
        Assert.Equal("BEVEL111", (await Fails(() => d.GetAsync(new Uri("https://github.com/x"), 1000, default))).Code);
        Assert.Single(h.Requests);
    }

    [Fact]
    public async Task Client_that_followed_a_redirect_itself_fails_closed()
    {
        var h = new Handler(r => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[10]),
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://objects.githubusercontent.com/y"),
        });
        var d = new PagefindDownloader(() => new HttpClient(h, false));
        Assert.Equal("BEVEL111", (await Fails(() => d.GetAsync(new Uri("https://github.com/x"), 1000, default))).Code);
    }

    [Fact]
    public void App_registered_named_client_is_never_used_by_the_package()
    {
        var built = 0;
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddLogging();
        services.AddHttpClient("Bevel.Pagefind").ConfigurePrimaryHttpMessageHandler(() =>
        {
            built++;
            return new SocketsHttpHandler { AllowAutoRedirect = true };
        });
        services.AddBevelPagefind();
        using var sp = services.BuildServiceProvider();
        Assert.NotNull(sp.GetRequiredService<IPagefindBinaryResolver>());
        Assert.Equal(0, built);
    }

    [Fact]
    public async Task Download_cap_aborts()
    {
        var d = new PagefindDownloader(() => new HttpClient(new Handler(_ => Ok(new byte[5000])), false));
        var e = await Fails(() => d.GetAsync(new Uri("https://github.com/x"), 1000, default));
        Assert.Equal("BEVEL111", e.Code);
    }

    [Fact]
    public async Task Download_cap_aborts_without_content_length()
    {
        var d = new PagefindDownloader(() => new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new MemoryStream(new byte[5000])),
        }), false));
        await Fails(() => d.GetAsync(new Uri("https://github.com/x"), 1000, default));
    }

    // ---- archive layout ------------------------------------------------------------------------------------------------------

    private string Extract(byte[] archive, string name = "pagefind", long maxInflated = PagefindDownloader.MaxInflatedBytes, long maxEntry = PagefindDownloader.MaxEntryBytes)
    {
        var dest = Path.Combine(_cache, "out-" + Guid.NewGuid().ToString("N"));
        try { PagefindDownloader.ExtractSingleBinary(archive, name, dest, maxInflated, maxEntry); }
        catch { Assert.False(File.Exists(dest)); throw; }
        return dest;
    }

    [Fact]
    public void Extract_accepts_single_root_file_and_leading_dot_slash()
    {
        Assert.Equal(BinaryBytes, File.ReadAllBytes(Extract(GoodArchive())));
        Assert.Equal(BinaryBytes, File.ReadAllBytes(Extract(GoodArchive("./pagefind"))));
        Assert.Equal(BinaryBytes, File.ReadAllBytes(Extract(GoodArchive("pagefind.exe"), "pagefind.exe")));
    }

    public static TheoryData<string, byte[]> BadArchives() => new()
    {
        { "traversal", GoodArchive("../pagefind") },
        { "nested", GoodArchive("bin/pagefind") },
        { "double dot-slash", GoodArchive("././pagefind") },
        { "absolute", GoodArchive("/pagefind") },
        { "wrong name", GoodArchive("pagefind-linux") },
        { "wrong case", GoodArchive("Pagefind") },
        { "symlink", Archive(("pagefind", TarEntryType.SymbolicLink, null, "/etc/passwd")) },
        { "hardlink", Archive(("pagefind", TarEntryType.HardLink, null, "x")) },
        { "directory", Archive(("pagefind", TarEntryType.Directory, null, null)) },
        { "extra entry", Archive(("pagefind", TarEntryType.RegularFile, BinaryBytes, null), ("README.md", TarEntryType.RegularFile, "x"u8.ToArray(), null)) },
        { "extra dir first", Archive(("dir/", TarEntryType.Directory, null, null), ("pagefind", TarEntryType.RegularFile, BinaryBytes, null)) },
        { "empty", Archive() },
        { "not gzip", "not an archive"u8.ToArray() },
    };

    [Theory]
    [MemberData(nameof(BadArchives))]
    public void Extract_rejects_unexpected_layouts(string _, byte[] archive)
    {
        var e = Assert.Throws<BevelPagefindException>(() => Extract(archive));
        Assert.Equal("BEVEL111", e.Code);
    }

    [Fact]
    public void Extract_entry_cap_and_inflation_cap()
    {
        var big = GoodArchive(content: new byte[10_000]);
        Assert.Equal("BEVEL111", Assert.Throws<BevelPagefindException>(() => Extract(big, maxEntry: 5_000)).Code);
        Assert.Equal("BEVEL111", Assert.Throws<BevelPagefindException>(() => Extract(big, maxInflated: 2_000)).Code);
        Assert.Equal(10_000, new FileInfo(Extract(big)).Length);
    }

    [Fact]
    public async Task Bad_archive_with_matching_hash_caches_nothing()
    {
        var (r, _, _, _) = WithHash(GoodArchive("evil"));
        Assert.Equal("BEVEL111", (await Fails(async () => await r.ResolveAsync(default))).Code);
        var dir = Path.Combine(_cache, Version, "osx-arm64");
        Assert.False(File.Exists(Path.Combine(dir, "entry.json")));
        Assert.DoesNotContain(Directory.GetFiles(dir), f => !f.EndsWith(".lock"));
    }

    // ---- Unix ancestor walk --------------------------------------------------------------------------------------------------

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Unix_walk_accepts_private_dir_and_binary()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only");
        var sub = Path.Combine(_cache, "a", "b");
        Directory.CreateDirectory(sub, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.SetUnixFileMode(Path.Combine(_cache, "a"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var bin = Path.Combine(sub, "pagefind");
        File.WriteAllText(bin, "x");
        File.SetUnixFileMode(bin, (UnixFileMode)0b111_101_101);
        Assert.Null(UnixPathTrust.Check(sub, bin));
    }

    [Theory]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherWrite)]
    [UnsupportedOSPlatform("windows")]
    public void Unix_walk_rejects_group_or_other_writable_ancestor(UnixFileMode extra)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only");
        var parent = Path.Combine(_cache, "p");
        var child = Path.Combine(parent, "c");
        Directory.CreateDirectory(child);
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | extra);
        var v = UnixPathTrust.Check(child, null);
        Assert.NotNull(v);
        Assert.Contains(parent, v);
        Assert.Contains("writable", v);
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Unix_walk_rejects_writable_binary()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only");
        var bin = Path.Combine(_cache, "pagefind");
        File.WriteAllText(bin, "x");
        File.SetUnixFileMode(bin, (UnixFileMode)0b111_111_101);
        Assert.Contains("writable", UnixPathTrust.Check(_cache, bin));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Unix_walk_accepts_sticky_root_owned_tmp()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only");
        Assert.Null(UnixPathTrust.Check("/tmp", null)); // 1777 root:wheel; /tmp is a top-level root-owned alias on macOS
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Unix_walk_rejects_user_symlink_component_and_symlinked_binary()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only");
        var real = Path.Combine(_cache, "real");
        Directory.CreateDirectory(real);
        var link = Path.Combine(_cache, "link");
        Directory.CreateSymbolicLink(link, real);
        Assert.Contains("symbolic link", UnixPathTrust.Check(Path.Combine(link, "x"), null) ?? UnixPathTrust.Check(link, null));

        File.WriteAllText(Path.Combine(real, "target"), "x");
        File.CreateSymbolicLink(Path.Combine(real, "pagefind"), Path.Combine(real, "target"));
        Assert.Contains("symbolic link", UnixPathTrust.Check(real, Path.Combine(real, "pagefind")));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public void Unix_walk_follows_root_owned_toplevel_alias()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "macOS /var -> /private/var");
        Assert.Null(UnixPathTrust.Check("/var/folders", null));
    }

    [Fact]
    [UnsupportedOSPlatform("windows")]
    public async Task Resolver_fails_closed_on_untrusted_cache_path()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix only");
        File.SetUnixFileMode(_cache, (UnixFileMode)0b111_111_111);
        var archive = GoodArchive();
        var (r, h, _, _) = WithHash(archive);
        var e = await Fails(async () => await r.ResolveAsync(default));
        Assert.Equal("BEVEL111", e.Code);
        Assert.Contains("BEVEL_PAGEFIND_CACHE", e.Message);
        Assert.Empty(h.Requests);
        File.SetUnixFileMode(_cache, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    // ---- Windows rule logic (synthetic descriptors) -----------------------------------------------------------------------------

    private const string Me = "S-1-5-21-1-2-3-1001";
    private const string Everyone = "S-1-1-0";
    private const string Users = "S-1-5-32-545";
    private const string AuthUsers = "S-1-5-11";
    private const string Other = "S-1-5-21-1-2-3-1002";
    private const int Read = 0x120089;
    private const int Full = 0x1F01FF;
    private const int AddDir = WindowsPathPolicy.FileAppendData; // FILE_ADD_SUBDIRECTORY

    private static WindowsNode Node(string path, string owner = WindowsPathPolicy.Administrators, bool reparse = false, params WindowsAce[] aces) => new(path, reparse, owner, aces);
    private static WindowsAce Allow(string sid, int rights, bool inheritOnly = false) => new(sid, true, rights, inheritOnly);

    private static List<WindowsNode> DefaultChain(params WindowsAce[] cacheAces) =>
    [
        Node(@"C:\", WindowsPathPolicy.TrustedInstaller, aces: [Allow(AuthUsers, AddDir), Allow(Users, Read), Allow(WindowsPathPolicy.System, Full)]),
        Node(@"C:\Users", WindowsPathPolicy.System, aces: [Allow(Users, Read), Allow(WindowsPathPolicy.Administrators, Full)]),
        Node(@"C:\Users\me", Me, aces: [Allow(Me, Full), Allow(WindowsPathPolicy.System, Full)]),
        Node(@"C:\Users\me\cache", Me, aces: [Allow(Me, Full), ..cacheAces]),
        Node(@"C:\Users\me\cache\1.7.0", Me, aces: [Allow(Me, Full)]),
        Node(@"C:\Users\me\cache\1.7.0\win-x64", Me, aces: [Allow(Me, Full)]),
        Node(@"C:\Users\me\cache\1.7.0\win-x64\pagefind.exe", Me, aces: [Allow(Me, Full)]),
    ];

    [Fact]
    public void Windows_default_acls_pass() => Assert.Null(WindowsPathPolicy.Check(DefaultChain(), 3, Me));

    [Fact]
    public void Windows_create_folder_on_volume_root_is_allowed() =>
        Assert.Null(WindowsPathPolicy.Check(DefaultChain(), 3, Me)); // Authenticated Users has FILE_ADD_SUBDIRECTORY on C:\ in DefaultChain

    [Theory]
    [InlineData(Everyone)]
    [InlineData(Users)]
    [InlineData(AuthUsers)]
    [InlineData(Other)]
    public void Windows_untrusted_write_on_cache_root_fails(string sid)
    {
        var v = WindowsPathPolicy.Check(DefaultChain(Allow(sid, WindowsPathPolicy.FileWriteData)), 3, Me);
        Assert.NotNull(v);
        Assert.Contains(sid, v);
        Assert.Contains(@"C:\Users\me\cache", v);
    }

    [Theory]
    [InlineData(WindowsPathPolicy.FileAppendData)]
    [InlineData(WindowsPathPolicy.FileWriteEa)]
    [InlineData(WindowsPathPolicy.FileWriteAttributes)]
    [InlineData(WindowsPathPolicy.FileDeleteChild)]
    [InlineData(WindowsPathPolicy.Delete)]
    [InlineData(WindowsPathPolicy.WriteDac)]
    [InlineData(WindowsPathPolicy.WriteOwner)]
    [InlineData(WindowsPathPolicy.GenericAll)]
    public void Windows_each_modify_right_on_cache_root_fails(int right) =>
        Assert.NotNull(WindowsPathPolicy.Check(DefaultChain(Allow(Everyone, right)), 3, Me));

    [Fact]
    public void Windows_read_only_for_everyone_and_inherit_only_aces_pass() =>
        Assert.Null(WindowsPathPolicy.Check(DefaultChain(Allow(Everyone, Read), Allow(Everyone, Full, inheritOnly: true)), 3, Me));

    [Fact]
    public void Windows_deny_aces_are_ignored_not_trusted()
    {
        var chain = DefaultChain(new WindowsAce(Everyone, false, Full));
        Assert.Null(WindowsPathPolicy.Check(chain, 3, Me));
    }

    [Fact]
    public void Windows_reparse_point_anywhere_fails_except_volume_root()
    {
        var chain = DefaultChain();
        chain[0] = chain[0] with { IsReparsePoint = true };
        Assert.Null(WindowsPathPolicy.Check(chain, 3, Me));
        for (var i = 1; i < chain.Count; i++)
        {
            var c = DefaultChain();
            c[i] = c[i] with { IsReparsePoint = true };
            Assert.Contains("reparse", WindowsPathPolicy.Check(c, 3, Me));
        }
    }

    [Fact]
    public void Windows_ancestor_owned_by_untrusted_user_fails()
    {
        var chain = DefaultChain();
        chain[1] = chain[1] with { OwnerSid = Other };
        var v = WindowsPathPolicy.Check(chain, 3, Me);
        Assert.Contains(@"C:\Users", v);
        Assert.Contains(Other, v);
    }

    [Fact]
    public void Windows_ancestor_replaceable_by_untrusted_fails_but_creatable_passes()
    {
        // Above the cache root: DELETE / WRITE_DAC / WRITE_OWNER on the component, or DELETE_CHILD on its parent, fail.
        foreach (var right in new[] { WindowsPathPolicy.Delete, WindowsPathPolicy.WriteDac, WindowsPathPolicy.WriteOwner })
        {
            var chain = DefaultChain();
            chain[2] = chain[2] with { Aces = [Allow(Me, Full), Allow(Users, right)] };
            Assert.Contains("replaced", WindowsPathPolicy.Check(chain, 3, Me));
        }

        var parentDeleteChild = DefaultChain();
        parentDeleteChild[1] = parentDeleteChild[1] with { Aces = [Allow(Users, WindowsPathPolicy.FileDeleteChild)] };
        Assert.Contains("delete or rename", WindowsPathPolicy.Check(parentDeleteChild, 3, Me));

        var creatable = DefaultChain();
        creatable[2] = creatable[2] with { Aces = [Allow(Me, Full), Allow(Users, WindowsPathPolicy.FileWriteData | AddDir | WindowsPathPolicy.FileWriteAttributes)] };
        Assert.Null(WindowsPathPolicy.Check(creatable, 3, Me)); // only create/modify-content rights, not replace
    }

    [Fact]
    public void Windows_binary_file_and_subdirs_use_modify_rule()
    {
        var chain = DefaultChain();
        chain[6] = chain[6] with { Aces = [Allow(Me, Full), Allow(Users, WindowsPathPolicy.FileWriteData)] };
        Assert.Contains("pagefind.exe", WindowsPathPolicy.Check(chain, 3, Me));
        var sub = DefaultChain();
        sub[5] = sub[5] with { Aces = [Allow(Me, Full), Allow(AuthUsers, WindowsPathPolicy.FileAppendData)] };
        Assert.Contains("win-x64", WindowsPathPolicy.Check(sub, 3, Me));
    }

    [Fact]
    public void Windows_trusted_installer_and_admin_owners_pass()
    {
        var chain = DefaultChain();
        chain[1] = chain[1] with { OwnerSid = WindowsPathPolicy.TrustedInstaller };
        chain[2] = chain[2] with { OwnerSid = WindowsPathPolicy.Administrators };
        Assert.Null(WindowsPathPolicy.Check(chain, 3, Me));
    }

    // ---- real network (manual) -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Integration_resolves_real_pinned_binary_and_runs_version()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("BEVEL_PAGEFIND_INTEGRATION") == "1", "set BEVEL_PAGEFIND_INTEGRATION=1");
        var log = new CapturingLog();
        var resolver = new PagefindBinaryResolver(Options.Create(new BevelPagefindOptions { CacheDirectory = _cache }), log);
        await using var bin = await resolver.ResolveAsync(default);
        Assert.Equal(PagefindTrust.Pinned, bin.Trust);
        var result = await new PagefindProcessRunner(Microsoft.Extensions.Logging.Abstractions.NullLogger<PagefindProcessRunner>.Instance)
            .RunAsync(bin.Path, ["--version"], TimeSpan.FromSeconds(30), default);
        Assert.Equal(0, result.ExitCode);

        // second resolve is a verified cache hit
        await using var again = await resolver.ResolveAsync(default);
        Assert.Equal(bin.Path, again.Path);
        var psi = new System.Diagnostics.ProcessStartInfo(bin.Path, "--version") { RedirectStandardOutput = true };
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = (await p.StandardOutput.ReadToEndAsync()).Trim();
        await p.WaitForExitAsync();
        TestContext.Current.SendDiagnosticMessage("pagefind --version => " + output);
        Assert.Contains("1.6.0", output);
    }
}
