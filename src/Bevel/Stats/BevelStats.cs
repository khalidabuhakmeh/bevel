using System.Globalization;

namespace Bevel;

/// <summary>
///     What Bevel processed: the datasets built at build time, the routes mapped, and (after an export in this process)
///     what the export wrote. Get one with <c>await app.GetBevelStatsAsync()</c>; <see cref="ToString" /> and
///     <see cref="WriteTo" /> render a compact table.
/// </summary>
/// <param name="Environment">Environment the build-time code (processors, loaders) ran under; null when unknown.</param>
/// <param name="DataStepDuration">How long the data step of the build took; null when unknown.</param>
/// <param name="Datasets">Datasets in build order.</param>
/// <param name="Warnings">Warnings raised during the data step.</param>
/// <param name="Routes">Routes currently mapped.</param>
/// <param name="Export">Result of the last export in this process; null when none ran.</param>
public sealed record BevelStats(
    string? Environment,
    TimeSpan? DataStepDuration,
    IReadOnlyList<BevelDatasetStats> Datasets,
    IReadOnlyList<BevelWarningStats> Warnings,
    BevelRouteStats Routes,
    BevelExportStats? Export)
{
    /// <summary>Writes the table (see <see cref="ToString" />) to <paramref name="writer" />.</summary>
    public void WriteTo(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        var ci = CultureInfo.InvariantCulture;

        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(Environment)) details.Add($"built for {Environment}");
        if (DataStepDuration is { } d)
        {
            details.Add($"data step {d.TotalMilliseconds.ToString("0", ci)} ms");
            details.Add("last data run");
        }

        writer.WriteLine(details.Count == 0 ? "Bevel" : $"Bevel ({string.Join(", ", details)})");

        if (Datasets.Count > 0)
        {
            var rows = Datasets.Select(static d => new[]
            {
                d.Name, d.Kind, d.Items.ToString(CultureInfo.InvariantCulture),
                d.Files > 0 ? d.Files.ToString(CultureInfo.InvariantCulture) : "",
                FormatTime(d.LoadTime + d.ProcessorTime),
                string.Join(", ", d.Removed.OrderBy(static r => r.Key, StringComparer.Ordinal)
                    .Select(static r => $"{r.Value.ToString(CultureInfo.InvariantCulture)} by {r.Key}"))
            }).ToList();
            string[] header = ["Dataset", "Kind", "Items", "Files", "Time", "Removed"];
            var w = new int[5];
            for (var i = 0; i < 5; i++) w[i] = Math.Max(header[i].Length, rows.Max(r => r[i].Length));

            string Line(string[] c)
            {
                return
                    $"  {c[0].PadRight(w[0])}  {c[1].PadRight(w[1])}  {c[2].PadLeft(w[2])}  {c[3].PadLeft(w[3])}  {c[4].PadLeft(w[4])}  {c[5]}"
                        .TrimEnd();
            }

            writer.WriteLine(Line(header));
            foreach (var r in rows) writer.WriteLine(Line(r));
        }

        if (Warnings.Count > 0)
        {
            var codes = string.Join(", ", Warnings.Select(static w => w.Code).Distinct().OrderBy(static c => c,
                StringComparer.Ordinal));
            writer.WriteLine($"  Warnings: {Warnings.Count.ToString(ci)} ({codes})");
        }

        writer.WriteLine(
            $"  Routes: {Routes.Pages.ToString(ci)} pages, {Routes.Files.ToString(ci)} files ({Routes.Exported.ToString(ci)} exported, {Routes.Excluded.ToString(ci)} excluded)");
        if (Export is { } e)
            writer.WriteLine(
                $"  Export: {e.Written.ToString(ci)} written, {e.Unchanged.ToString(ci)} unchanged, {e.Deleted.ToString(ci)} deleted ({FormatSize(e.TotalBytes)})");
    }

    /// <summary>The same compact aligned table <see cref="WriteTo" /> writes (invariant culture).</summary>
    public override string ToString()
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        WriteTo(writer);
        return writer.ToString().TrimEnd('\r', '\n');
    }

    internal static string FormatTime(TimeSpan t)
    {
        return t.TotalSeconds < 10
            ? $"{t.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)} ms"
            : $"{t.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
    }

    internal static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double v = bytes;
        var u = 0;
        while (v >= 1024 && u < units.Length - 1)
        {
            v /= 1024;
            u++;
        }

        return u == 0
            ? $"{bytes.ToString(CultureInfo.InvariantCulture)} B"
            : $"{v.ToString("0.0", CultureInfo.InvariantCulture)} {units[u]}";
    }
}

/// <summary>One dataset of the data step.</summary>
/// <param name="Name">Dataset name; group datasets are <c>Parent.Member</c>.</param>
/// <param name="Kind"><c>markdown</c>, <c>json</c>, <c>yaml</c>, <c>xml</c>, <c>loader</c> or <c>group</c>.</param>
/// <param name="Items">Items in the dataset (1 for a single object; groups for a group dataset).</param>
/// <param name="Files">Source files read (for a loader, the files it registered).</param>
/// <param name="Removed">Items removed by processors, keyed by processor name.</param>
/// <param name="LoadTime">Time reading, binding, ordering, checking <c>[Unique]</c> and resolving references (total minus processors).</param>
/// <param name="ProcessorTime">Time spent inside the member and type-level processors of the dataset.</param>
public sealed record BevelDatasetStats(
    string Name,
    string Kind,
    int Items,
    int Files,
    IReadOnlyDictionary<string, int> Removed,
    TimeSpan LoadTime = default,
    TimeSpan ProcessorTime = default);

/// <summary>A warning raised during the data step.</summary>
public sealed record BevelWarningStats(string Code, string Message);

/// <summary>Routes currently mapped.</summary>
/// <param name="Pages">Razor page routes.</param>
/// <param name="Files">Other routes (RSS, JSON, ...).</param>
/// <param name="Exported">Routes that are exported.</param>
/// <param name="Excluded">Routes excluded with <c>ExcludeFromStaticExport()</c>.</param>
public sealed record BevelRouteStats(int Pages, int Files, int Exported, int Excluded);

/// <summary>What the last export in this process did.</summary>
/// <param name="Written">Files written or replaced (pages and copied assets).</param>
/// <param name="Unchanged">Files already identical on disk.</param>
/// <param name="Deleted">Stale files removed.</param>
/// <param name="TotalBytes">Total size of the exported files.</param>
public sealed record BevelExportStats(int Written, int Unchanged, int Deleted, long TotalBytes);
