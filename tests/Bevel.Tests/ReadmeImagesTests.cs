using System.Text.RegularExpressions;
using Xunit;

namespace Bevel.Tests;

/// <summary>NuGet.org only renders README images from allowed domains over absolute https URLs.</summary>
public sealed partial class ReadmeImagesTests
{
    private const string RawPrefix = "https://raw.githubusercontent.com/khalidabuhakmeh/bevel/main/";

    [Fact]
    public void ReadmeImagesUseAllowedAbsoluteUrlsAndExist()
    {
        var root = FindRepoRoot();
        var readme = File.ReadAllText(Path.Combine(root, "README.md"));
        var prose = CodeRegex().Replace(readme, "");
        var urls = ImageRegex().Matches(prose).Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(urls);

        foreach (var url in urls)
        {
            Assert.True(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps,
                $"Image must be an absolute https URL: {url}");
            var allowed = uri.Host is "raw.githubusercontent.com" or "img.shields.io"
                          || (uri.Host == "github.com" &&
                              uri.AbsolutePath.EndsWith("badge.svg", StringComparison.Ordinal));
            Assert.True(allowed, $"Domain is not allowed on NuGet.org: {url}");

            if (url.StartsWith(RawPrefix, StringComparison.Ordinal))
            {
                var path = url[RawPrefix.Length..];
                Assert.True(File.Exists(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar))),
                    $"Referenced file does not exist: {path}");
            }
            else if (uri.Host == "raw.githubusercontent.com")
            {
                Assert.Fail($"raw.githubusercontent.com images must come from {RawPrefix}: {url}");
            }
        }
    }

    /// <summary>NuGet.org shows raw HTML as literal text, so packed READMEs must use Markdown only.</summary>
    [Fact]
    public void PackedReadmesContainNoRawHtml()
    {
        var root = FindRepoRoot();
        var readmes = Directory.GetDirectories(Path.Combine(root, "src"))
            .Select(dir => Path.Combine(dir, "README.md"))
            .Where(File.Exists)
            .Append(Path.Combine(root, "README.md"));

        foreach (var file in readmes)
        {
            var prose = CodeRegex().Replace(File.ReadAllText(file), "");
            var tags = HtmlTagRegex().Matches(prose).Select(m => m.Value).Distinct().ToList();
            Assert.True(tags.Count == 0,
                $"{Path.GetRelativePath(root, file)} has raw HTML that NuGet.org will not render: {string.Join(", ", tags)}");
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "README.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("README.md not found");
    }

    [GeneratedRegex(@"```.*?```|`[^`\n]*`", RegexOptions.Singleline)]
    private static partial Regex CodeRegex();

    [GeneratedRegex(@"!\[[^\]]*\]\(([^)\s]+)\)")]
    private static partial Regex ImageRegex();

    [GeneratedRegex(@"</?[a-zA-Z][a-zA-Z0-9-]*(\s[^>]*)?/?>")]
    private static partial Regex HtmlTagRegex();
}
