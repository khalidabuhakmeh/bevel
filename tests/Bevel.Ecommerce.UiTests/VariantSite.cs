using System.Text.RegularExpressions;

namespace Bevel.Ecommerce.UiTests;

/// <summary>
/// An isolated copy of the sample (artifacts/ecommerce-test-variants/&lt;name&gt;/site) with its ProjectReferences pointed at the
/// repo's src. Tests edit the copy's Markdown, build it (--no-dependencies: src projects are already built) and optionally
/// export it. The live sample is never modified.
/// </summary>
public sealed class VariantSite
{
    public string Root { get; }
    public string Dir => Path.Combine(Root, "site");
    public string Output => Path.Combine(Root, "out");
    public string Product(string slug) => Path.Combine(Dir, "Data", "Products", slug + ".md");

    public VariantSite(string name)
    {
        Root = Path.Combine(EcommerceSiteFixture.RepoRoot, "artifacts", "ecommerce-test-variants", name);
        if (Directory.Exists(Root)) Directory.Delete(Root, true);
        Copy(EcommerceSiteFixture.SampleDir, Dir, true);
        var csproj = Path.Combine(Dir, "Bevel.Ecommerce.csproj");
        var src = Path.Combine(EcommerceSiteFixture.RepoRoot, "src");
        File.WriteAllText(csproj, File.ReadAllText(csproj).Replace(@"..\..\src", src));
    }

    private static void Copy(string from, string to, bool top)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from))
        {
            if (top is false && Regex.IsMatch(f, @"\.\d+w\.[0-9a-f]+\.webp$")) continue; // generated image variants
            File.Copy(f, Path.Combine(to, Path.GetFileName(f)));
        }
        foreach (var d in Directory.GetDirectories(from))
        {
            var name = Path.GetFileName(d);
            var rel = Path.GetRelativePath(EcommerceSiteFixture.SampleDir, d);
            if (name is "bin" or "obj" or "artifacts") continue;
            if (Path.GetDirectoryName(rel) == "wwwroot" && name is not ("css" or "fonts" or "js" or "img")) continue; // exported output
            Copy(d, Path.Combine(to, name), false);
        }
    }

    public void EditFrontMatter(string slug, string key, string value)
    {
        var path = Product(slug);
        var text = File.ReadAllText(path);
        var re = new Regex($@"^{Regex.Escape(key)}:.*$", RegexOptions.Multiline);
        Assert.True(re.IsMatch(text), $"{slug}: no '{key}:' line");
        File.WriteAllText(path, re.Replace(text, $"{key}: {value}", 1));
    }

    public Task<ProcResult> BuildAsync() =>
        Proc.TryRunAsync("dotnet", "build Bevel.Ecommerce.csproj -c Release --no-dependencies " + Proc.NoBuildServers, Dir, new());

    public async Task ExportAsync(string pathBase = EcommerceSiteFixture.PathBase)
    {
        var b = await BuildAsync();
        Assert.True(b.ExitCode == 0, "variant build failed:\n" + b.Output);
        await EcommerceSiteFixture.ExportAsync(Dir, "Bevel.Ecommerce.csproj", Output, pathBase);
    }
}
