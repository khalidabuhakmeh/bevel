using System.Text;
using System.Text.Json;
using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>Page object for the social card builder (/extensions/bevel-socialcards/builder/). Reused by Task 29.</summary>
public sealed class BuilderPage(IPage page, string url)
{
    public IPage Page { get; } = page;
    public string Url { get; } = url;

    public ILocator Frame => Page.GetByTitle("Social card preview");
    public ILocator Fallback => Page.Locator("[data-scb-fallback]");
    public ILocator App => Page.Locator("[data-scb-app]");
    public ILocator Status => Page.Locator(".scb__status");
    public ILocator Contrast => Page.Locator(".scb__contrast");
    public ILocator Control(string label) => Page.GetByLabel(label, new() { Exact = true });
    /// <summary>The Mapping select (the Mapping output tab panel is also labelled "Mapping").</summary>
    public ILocator Mapping => Page.GetByRole(AriaRole.Combobox, new() { Name = "Mapping", Exact = true });
    public ILocator Output(string name) => Page.Locator($"[data-out={name}] code");

    public async Task GotoAsync(string hash = "")
    {
        await Page.GotoAsync(Url + hash);
        await Frame.WaitForAsync();
    }

    public ILocator ZipButton => Page.GetByRole(AriaRole.Button, new() { Name = "Download all files as a zip" });

    /// <summary>Clicks "Download all (.zip)" and returns the suggested file name and the zip bytes.</summary>
    public async Task<(string FileName, byte[] Bytes)> DownloadZipAsync()
    {
        var download = await Page.RunAndWaitForDownloadAsync(() => ZipButton.ClickAsync());
        var path = await download.PathAsync();
        return (download.SuggestedFilename, await File.ReadAllBytesAsync(path));
    }

    public Task<string> OutputTextAsync(string name) => Output(name).TextContentAsync().ContinueWith(t => t.Result ?? "");

    /// <summary>Current normalized settings via the page's public test hook (window.socialCardBuilder).</summary>
    public async Task<string> SettingsJsonAsync() =>
        await Page.EvaluateAsync<string>("() => JSON.stringify(window.socialCardBuilder.getSettings())");

    public Task<string> HashAsync() => Page.EvaluateAsync<string>("() => location.hash");

    /// <summary>Builds a v1 share hash: #v=1&amp;s=base64url(JSON).</summary>
    public static string EncodeHash(object settings)
    {
        var b64 = Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(settings))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return "#v=1&s=" + b64;
    }

    public static string DecodeHashJson(string hash)
    {
        var s = hash[(hash.IndexOf("s=", StringComparison.Ordinal) + 2)..].Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Encoding.UTF8.GetString(Convert.FromBase64String(s));
    }
}
