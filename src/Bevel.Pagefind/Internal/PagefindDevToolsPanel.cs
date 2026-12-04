using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Internal;

/// <summary>Dev tools panel: status of the retained Pagefind dev index (read from its metadata file only).</summary>
internal sealed class PagefindDevToolsPanel(
    IOptions<BevelPagefindOptions> options,
    IHostEnvironment environment,
    TimeProvider? time = null) : IBevelDevToolsPanel
{
    private const long MaxFileBytes = 64 * 1024;
    internal const string RebuildHint = "dotnet run -- --bevel-build --bevel-out obj/bevel/site-preview";

    public string Id => "pagefind.index";
    public string Title => "Search index";
    public int Order => 400;
    public DevToolsPanelScope Scope => DevToolsPanelScope.Both;

    public ValueTask<DevToolsPanelResult> GetAsync(DevToolsContext context, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult(Build(context));
    }

    private DevToolsPanelResult Build(DevToolsContext context)
    {
        var root = environment.ContentRootPath;
        var dir = PagefindDevIndexPaths.Resolve(root, options.Value.DevIndexDirectory);
        if (dir is null)
            return DevToolsPanelResult.Unavailable("The Pagefind dev index directory is not a valid relative path inside the content root.");

        var rel = DevToolsText.Safe(Path.GetRelativePath(root, dir).Replace('\\', '/'), 200);
        var info = new DirectoryInfo(dir);
        if (!info.Exists || PagefindDevIndexPaths.IsLink(info))
            return Missing($"No Pagefind dev index at {rel}. Build one with: {RebuildHint}");

        var meta = ReadMeta(PagefindDevIndexPaths.MetadataPath(dir));
        var pages = ReadPageCount(Path.Combine(dir, "pagefind-entry.json"));
        var now = (time ?? TimeProvider.System).GetUtcNow();

        var rows = new List<DevToolsKeyValueRow> { new("Index", "present"), new("Directory", rel) };
        if (meta.BuiltAt is { } built)
        {
            rows.Add(new("Built at", built.UtcDateTime.ToString("u", CultureInfo.InvariantCulture)));
            rows.Add(new("Age", Age(now - built)));
        }
        else rows.Add(new("Built at", "unknown"));

        rows.Add(new("Pagefind version", meta.Version ?? "unknown"));
        rows.Add(new("Binary trust", meta.Trust ?? "unknown"));
        if (pages is { } n) rows.Add(new("Indexed pages", n.ToString(CultureInfo.InvariantCulture)));

        var blocks = new List<DevToolsBlock> { new DevToolsKeyValueBlock(rows) };
        if (context.PagePath is not null)
            blocks.Add(new DevToolsTextBlock("Per-page index membership is not determined; this is the site-wide index status."));
        blocks.Add(new DevToolsTextBlock($"The dev index is a snapshot of the last export and may be stale. Rebuild: {RebuildHint}"));

        return new DevToolsPanelResult
        {
            Status = meta.BuiltAt is null ? DevToolsPanelStatus.Warning : DevToolsPanelStatus.Ok,
            Freshness = DevToolsFreshness.LastExport, AsOf = meta.BuiltAt,
            Summary = meta.BuiltAt is { } b ? "Built " + Age(now - b) + " ago" : "Index present",
            Blocks = blocks
        };
    }

    private static DevToolsPanelResult Missing(string message) => new()
    {
        Status = DevToolsPanelStatus.Unavailable, Freshness = DevToolsFreshness.LastExport, Summary = "No dev index",
        Blocks = [new DevToolsTextBlock(message)]
    };

    private static string Age(TimeSpan span)
    {
        if (span < TimeSpan.Zero) span = TimeSpan.Zero;
        if (span.TotalMinutes < 1) return "under a minute";
        if (span.TotalHours < 1) return $"{(int)span.TotalMinutes} min";
        if (span.TotalDays < 1) return $"{(int)span.TotalHours} h";
        return $"{(int)span.TotalDays} d";
    }

    private static (DateTimeOffset? BuiltAt, string? Version, string? Trust) ReadMeta(string path)
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists || f.Length > MaxFileBytes || PagefindDevIndexPaths.IsLink(f)) return default;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return default;
            DateTimeOffset? built = r.TryGetProperty("builtAt", out var b) && b.ValueKind == JsonValueKind.String
                && DateTimeOffset.TryParse(b.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
            return (built, Str(r, "pagefindVersion", 40), Str(r, "trust", 40));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return default;
        }
    }

    private static string? Str(JsonElement r, string name, int max) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? DevToolsText.Safe(v.GetString(), max) : null;

    private static int? ReadPageCount(string path)
    {
        try
        {
            var f = new FileInfo(path);
            if (!f.Exists || f.Length > MaxFileBytes || PagefindDevIndexPaths.IsLink(f)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("languages", out var langs) || langs.ValueKind != JsonValueKind.Object) return null;
            long total = 0;
            foreach (var l in langs.EnumerateObject())
                if (l.Value.ValueKind == JsonValueKind.Object && l.Value.TryGetProperty("page_count", out var c) && c.TryGetInt32(out var n) && n >= 0)
                    total += n;
            return (int)Math.Min(total, int.MaxValue);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
