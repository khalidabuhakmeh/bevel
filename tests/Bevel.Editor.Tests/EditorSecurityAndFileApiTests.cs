using System.Net;
using System.Text.Json;

namespace Bevel.Editor.Tests;

public sealed class EditorSecurityAndFileApiTests
{
    [Fact]
    public async Task Strictly_loopback_even_when_DevTools_AllowRemote_is_enabled()
    {
        await using var host = await EditorTestHost.StartAsync(configureBevel: o =>
        {
            o.DevTools.AllowRemote = true;
            o.DevTools.AllowedHosts.Add("dev.lan");
        });

        var remoteIp = IPAddress.Parse("192.168.1.42");

        // Remote IP gets 404 on editor API & assets
        var (pingStatus, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/ping", hostHeader: "dev.lan", remoteIp: remoteIp);
        Assert.Equal(404, pingStatus);

        var (assetStatus, _, _) = await host.SendAsync("GET", "/_bevel-editor/assets/editor.js", hostHeader: "dev.lan", remoteIp: remoteIp, withDevHeader: false);
        Assert.Equal(404, assetStatus);

        // Remote IP page render gets zero editor markers/scripts
        var (pageStatus, _, html) = await host.SendAsync("GET", "/", hostHeader: "dev.lan", remoteIp: remoteIp, withDevHeader: false);
        Assert.Equal(200, pageStatus);
        Assert.DoesNotContain("bevel:edit", html);
        Assert.DoesNotContain("editor.js", html);
    }

    [Fact]
    public async Task Host_allowlist_custom_header_and_same_origin_write_checks_are_enforced()
    {
        await using var host = await EditorTestHost.StartAsync();

        // Spoofed Host rejected (DNS rebinding defense)
        var (badHost, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/ping", hostHeader: "evil.example");
        Assert.Equal(404, badHost);

        // Missing X-Bevel-DevTools header rejected
        var (noHeader, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/ping", withDevHeader: false);
        Assert.Equal(404, noHeader);

        // Cross-origin PUT rejected
        var (badOrigin, _, _) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            jsonBody: "{\"path\":\"Data/quotes.yml\",\"content\":\"- text: X\\n\",\"etag\":\"abc\"}",
            origin: "http://evil.example");
        Assert.Equal(403, badOrigin);

        var (badFetchSite, _, _) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            jsonBody: "{\"path\":\"Data/quotes.yml\",\"content\":\"- text: X\\n\",\"etag\":\"abc\"}",
            fetchSite: "cross-site");
        Assert.Equal(403, badFetchSite);
    }

    [Fact]
    public async Task Allowlist_rejects_traversal_unlisted_files_appsettings_and_symlinks()
    {
        await using var host = await EditorTestHost.StartAsync();

        var (trav, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=../secret.txt");
        Assert.Equal(400, trav);

        var (appSettings, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=appsettings.json");
        Assert.Equal(400, appSettings);

        var (unlisted, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=Data/unlisted.yml");
        Assert.Equal(403, unlisted);

        // Replace allowlisted Data/notes.xml with a symlink pointing outside project root
        var outside = Path.Combine(Path.GetTempPath(), $"bevel-outside-{Guid.NewGuid():N}.xml");
        await File.WriteAllTextAsync(outside, "<secret/>");
        try
        {
            var target = Path.Combine(host.Root, "Data", "notes.xml");
            File.Delete(target);
            File.CreateSymbolicLink(target, outside);

            var (symStatus, _, _) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=Data/notes.xml");
            Assert.Equal(403, symStatus);
        }
        finally
        {
            if (File.Exists(outside)) File.Delete(outside);
        }
    }

    [Fact]
    public async Task Read_and_write_enforce_ETag_syntax_validation_force_override_and_preserve_CRLF()
    {
        await using var host = await EditorTestHost.StartAsync(configureEditor: o => o.Ide = EditorIde.VsCode);

        // 1. Read allowlisted YAML file + verify IDE link present only because configured
        var (rStatus, _, rBody) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=Data/quotes.yml&line=2");
        Assert.Equal(200, rStatus);
        using var rDoc = JsonDocument.Parse(rBody);
        var etag = rDoc.RootElement.GetProperty("etag").GetString()!;
        Assert.Equal("yaml", rDoc.RootElement.GetProperty("format").GetString());
        Assert.StartsWith("vscode://file/", rDoc.RootElement.GetProperty("ideUri").GetString());
        Assert.EndsWith(":2", rDoc.RootElement.GetProperty("ideUri").GetString());

        // 2. Broken YAML rejected with 422 + line number without touching disk
        var badYaml = JsonSerializer.Serialize(new { path = "Data/quotes.yml", content = "- text: [unterminated\n", etag });
        var (badYamlStatus, _, badYamlBody) = await host.SendAsync("PUT", "/_bevel-editor/v1/file", badYaml, origin: "http://localhost");
        Assert.Equal(422, badYamlStatus);
        using (var d = JsonDocument.Parse(badYamlBody))
            Assert.Equal("syntax_error", d.RootElement.GetProperty("error").GetString());
        Assert.Contains("First quote", await File.ReadAllTextAsync(Path.Combine(host.Root, "Data", "quotes.yml")));

        // 3. Broken JSON rejected with 422
        var (_, _, jBody) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=Data/config.json");
        var jEtag = JsonDocument.Parse(jBody).RootElement.GetProperty("etag").GetString()!;
        var (badJsonStatus, _, _) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            JsonSerializer.Serialize(new { path = "Data/config.json", content = "{ \"title\": ", etag = jEtag }),
            origin: "http://localhost");
        Assert.Equal(422, badJsonStatus);

        // 4. Broken Markdown front matter rejected with 422
        var (_, _, mBody) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=Data/post.md");
        var mEtag = JsonDocument.Parse(mBody).RootElement.GetProperty("etag").GetString()!;
        var (badMdStatus, _, _) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            JsonSerializer.Serialize(new { path = "Data/post.md", content = "---\ntitle: [bad\n---\nBody\n", etag = mEtag }),
            origin: "http://localhost");
        Assert.Equal(422, badMdStatus);

        // 5. Force override writes despite 422 when explicitly requested
        var (forceStatus, _, _) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            JsonSerializer.Serialize(new { path = "Data/config.json", content = "{ \"broken\": ", etag = jEtag, force = true }),
            origin: "http://localhost");
        Assert.Equal(200, forceStatus);

        // 6. ETag mismatch returns 409 Conflict with latest disk content
        var (conflictStatus, _, conflictBody) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            JsonSerializer.Serialize(new { path = "Data/quotes.yml", content = "- text: Stale\n", etag = "wrong-etag" }),
            origin: "http://localhost");
        Assert.Equal(409, conflictStatus);
        using (var d = JsonDocument.Parse(conflictBody))
        {
            Assert.Equal("conflict", d.RootElement.GetProperty("error").GetString());
            Assert.Equal(etag, d.RootElement.GetProperty("currentEtag").GetString());
        }

        // 7. Valid save preserves CRLF when file originally used CRLF
        var crlfPath = Path.Combine(host.Root, "Data", "quotes.yml");
        await File.WriteAllTextAsync(crlfPath, "- text: One\r\n- text: Two\r\n");
        var (_, _, r2Body) = await host.SendAsync("GET", "/_bevel-editor/v1/file?path=Data/quotes.yml");
        var crlfEtag = JsonDocument.Parse(r2Body).RootElement.GetProperty("etag").GetString()!;

        var (okStatus, _, okBody) = await host.SendAsync("PUT", "/_bevel-editor/v1/file",
            JsonSerializer.Serialize(new { path = "Data/quotes.yml", content = "- text: Updated\n- text: Two\n", etag = crlfEtag }),
            origin: "http://localhost");
        Assert.Equal(200, okStatus);
        var savedRaw = await File.ReadAllTextAsync(crlfPath);
        Assert.Equal("- text: Updated\r\n- text: Two\r\n", savedRaw);
        Assert.NotEqual(crlfEtag, JsonDocument.Parse(okBody).RootElement.GetProperty("etag").GetString());
    }

    [Fact]
    public async Task Embedded_editor_assets_serve_with_ETag_and_reject_unknown_names()
    {
        await using var host = await EditorTestHost.StartAsync();

        var (jsStatus, headers, js) = await host.SendAsync("GET", "/_bevel-editor/assets/editor.js", withDevHeader: false);
        Assert.Equal(200, jsStatus);
        Assert.Contains("bevel-editor", js);
        Assert.False(string.IsNullOrEmpty(headers.ETag.ToString()));

        var (cssStatus, _, css) = await host.SendAsync("GET", "/_bevel-editor/assets/editor.css", withDevHeader: false);
        Assert.Equal(200, cssStatus);
        Assert.Contains(".ed-drawer", css);

        var (unknownStatus, _, _) = await host.SendAsync("GET", "/_bevel-editor/assets/secret.js", withDevHeader: false);
        Assert.Equal(404, unknownStatus);
    }
}
