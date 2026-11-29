using System.Globalization;
using CsvHelper;

namespace Bevel.SampleBlog.Data;

/// <summary>
///     A custom C# loader: any source Bevel has no format for (here CSV, read with CsvHelper) can be a dataset.
///     <para>
///         Dataset: .NET release history from dotnet/core release metadata (MIT):
///         https://github.com/dotnet/core/blob/main/release-notes/releases-index.json plus each version's releases.json.
///         Note: 9.0's metadata lists 9.0.0 on 2024-12-03; the announced GA date, 2024-11-12, is used here.
///     </para>
///     <para>
///         Incremental builds: the loader reads the file itself (not through a <c>context.Read*Async</c> helper), so it
///         must call <see cref="BevelLoadContext.RegisterInputFile" />. Otherwise editing the CSV would not rerun
///         the prebuild.
///     </para>
///     <para>
///         Supported / end of life comes from the <c>SupportPhase</c> column, not <c>DateTime.Now</c>: data is built once
///         and then frozen (and incremental builds skip the loader when inputs are unchanged), so time-based logic
///         would go stale. Refresh the CSV to change a phase.
///     </para>
/// </summary>
public sealed class DotNetReleasesLoader : IBevelDataLoader<IReadOnlyList<DotNetRelease>>
{
    public string Name => "Releases";

    public Task<IReadOnlyList<DotNetRelease>> LoadAsync(BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var path = context.ResolvePath("Data/Releases/dotnet-releases.csv");
        context.RegisterInputFile(path);

        // CsvHelper 34 reads by header name; numbers and dates are parsed with the invariant culture on purpose.
        using var reader = CsvReader.FromFile(path);
        var releases = new List<DotNetRelease>();
        var culture = CultureInfo.InvariantCulture;
        var released = reader.GetFieldIndex("Released");
        var endOfSupport = reader.GetFieldIndex("EndOfSupport");
        var patchReleases = reader.GetFieldIndex("PatchReleases");
        while (reader.Read())
            releases.Add(new DotNetRelease(
                reader.GetString("Version"),
                reader.GetString("Product"),
                Enum.Parse<ReleaseType>(reader.GetString("ReleaseType"), true),
                reader.Parse<DateOnly>(released, culture),
                reader.Parse<DateOnly>(endOfSupport, culture),
                Enum.Parse<SupportPhase>(reader.GetString("SupportPhase"), true),
                reader.GetString("LatestPatch"),
                reader.GetString("LatestSdk"),
                reader.Parse<int>(patchReleases, culture)));

        context.Log($"Loaded {releases.Count} .NET releases from the CSV.");
        return Task.FromResult<IReadOnlyList<DotNetRelease>>(releases);
    }
}
