using System.Collections;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests.Data;

/// <summary>Temp project with prebuild run in-process and the generated SiteData loaded for inspection.</summary>
internal sealed class DataHarness : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), $"bevel-dh-{Guid.NewGuid():N}");
    public string Site => Path.Combine(Root, "site");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public DataHarness()
    {
        Directory.CreateDirectory(Path.Combine(Root, ".git"));
        Directory.CreateDirectory(Path.Combine(Site, "Data"));
    }

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, true);
    }

    public async Task WriteAsync(string relative, string text)
    {
        var path = Path.Combine(Site, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, text, Ct);
    }

    public async Task<PrebuildResult> BuildAsync(string models)
    {
        var file = Path.Combine(Site, "Data", "Models.cs");
        await File.WriteAllTextAsync(file, models, Ct);
        return await PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = Site,
            OutputDirectory = Path.Combine(Site, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct);
    }

    public async Task<object> LoadAsync(string models)
    {
        var result = await BuildAsync(models);
        var code = await SnapshotCompileHarness.ReadGeneratedAsync(result.GeneratedFilePath, Ct);
        var asm = SnapshotCompileHarness.CompileAndLoad(models, code);
        return Activator.CreateInstance(asm.GetType("Snap.SiteData")!)!;
    }

    public static List<object> Items(object data, string name)
    {
        return ((IEnumerable)data.GetType().GetProperty(name)!.GetValue(data)!).Cast<object>().ToList();
    }

    public static object? Get(object o, string name)
    {
        return o.GetType().GetProperty(name)!.GetValue(o);
    }
}
