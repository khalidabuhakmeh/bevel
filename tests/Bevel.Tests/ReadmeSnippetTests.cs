using System.Text;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Bevel.Tests;

/// <summary>
///     Extracts every <c>```csharp</c> block from README.md and compiles it against Bevel, so the docs cannot drift
///     from the API. Snippets are fragments, so each block is classified and compiled on its own:
///     <list type="bullet">
///         <item>
///             Declarations (records, classes, namespaces) compile as-is, with stub types for the app-specific
///             things the README mentions without defining (<c>Author</c>, <c>ISiteData</c>, page components,
///             <c>AddBlogServices</c> and so on) added only when the block does not declare them itself.
///         </item>
///         <item>
///             Statements (Program.cs lines such as <c>app.MapStatic...</c>) are wrapped in a method with
///             <c>args</c>, <c>builder</c> and <c>app</c> in scope, unless the block declares its own.
///         </item>
///         <item><c>...</c> placeholders are removed before compiling.</item>
///         <item>
///             A block preceded by <c>&lt;!-- snippet: skip reason --&gt;</c> is not compiled. A reason is mandatory.
///             Keep skips few and justified.
///         </item>
///     </list>
///     A block that does not compile and has no marker fails the test with file and line. Razor blocks are out of scope.
/// </summary>
public sealed partial class ReadmeSnippetTests
{
    private const string Usings = """
                                  global using System;
                                  global using System.Collections.Generic;
                                  global using System.IO;
                                  global using System.Linq;
                                  global using System.Threading;
                                  global using System.Threading.Tasks;
                                  global using Bevel;
                                  global using Microsoft.AspNetCore.Builder;
                                  global using Microsoft.AspNetCore.Components;
                                  global using Microsoft.Extensions.Configuration;
                                  global using Microsoft.Extensions.DependencyInjection;
                                  global using Microsoft.Extensions.Hosting;
                                  global using MySite.Pages;
                                  """;

    // Names the README uses without defining. Each stub is added only when the block does not declare that name.
    private static readonly (string Name, string Code)[] Stubs =
    [
        ("Author", "public sealed record Author(string Id, string Name);"),
        ("BlogPost", "public sealed record BlogPost(string Slug, string Title, string RawMarkdown, bool Draft);"),
        ("StubRendered", "public sealed record StubRendered(int WordCount);"),
        ("IBlogMarkdown", "public interface IBlogMarkdown { StubRendered Render(string markdown); int CountWords(string markdown); }"),
        ("IReadingTimeCalculator", "public interface IReadingTimeCalculator { int Minutes(int wordCount); }"),
        ("ReadingTime", "public enum ReadingTime { Quick, Long }"),
        ("BlogOptions", "public sealed class BlogOptions { }"),
        ("StubServices", """
                         public static class StubServices
                         {
                             public static IServiceCollection AddBlogServices(this IServiceCollection services, IConfiguration config) => services;
                         }
                         """)
    ];

    // Always present: the generated ISiteData shape the README snippets use, and the page components.
    private const string Always = """
                                  namespace MySite.Pages
                                  {
                                      public class HomePage : ComponentBase { }
                                      public class PostPage : ComponentBase { }
                                      public class TagPage : ComponentBase { }
                                      public class CategoryPage : ComponentBase { }
                                  }

                                  public sealed record StubPost(string Slug, string Title);
                                  public sealed record StubSite(string BaseUrl);
                                  public sealed class StubPosts : List<StubPost>
                                  {
                                      public IReadOnlyList<Group<StubPost>> Tags { get; } = [];
                                      public IReadOnlyList<Group<StubPost>> Categories { get; } = [];
                                  }
                                  public interface ISiteData
                                  {
                                      StubPosts Posts { get; }
                                      StubSite Site { get; }
                                  }
                                  """;

    [GeneratedRegex(@"<!--\s*snippet:\s*skip\b(?<reason>.*?)-->")]
    private static partial Regex SkipMarker();

    private sealed record Snippet(string File, int Line, string Code, string? SkipReason, bool HasSkipMarker);

    [Fact]
    public void ReadmeCsharpSnippets_CompileAgainstBevel()
    {
        var snippets = Extract(Path.Combine(RepoRoot(), "README.md")).ToList();
        Assert.True(snippets.Count >= 10, $"Only {snippets.Count} csharp blocks found; the extractor is broken.");

        var failures = new List<string>();
        var skipped = 0;
        foreach (var snippet in snippets)
        {
            if (snippet.HasSkipMarker)
            {
                if (string.IsNullOrWhiteSpace(snippet.SkipReason))
                    failures.Add($"{snippet.File}:{snippet.Line}: '<!-- snippet: skip -->' needs a reason.");
                else skipped++;
                continue;
            }

            var errors = Compile(snippet.Code);
            if (errors.Count > 0)
                failures.Add($"{snippet.File}:{snippet.Line}: does not compile (or add '<!-- snippet: skip reason -->' " +
                             $"before the block):{Environment.NewLine}  {string.Join(Environment.NewLine + "  ", errors)}");
        }

        Assert.True(skipped <= 3, $"{skipped} snippets are skipped; keep skips few.");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Harness_FailsOnABrokenSnippet_AndAcceptsWrappedFragments()
    {
        Assert.NotEmpty(Compile("var app = 1;\napp.MapStatic<HomePage>(\"/\");")); // app is an int here
        Assert.NotEmpty(Compile("public sealed record Broken(NoSuchType X);"));
        Assert.Empty(Compile("app.MapStatic<HomePage>(\"/\");"));
        Assert.Empty(Compile("public sealed record Ok(string Slug, ..., int N);"));
    }

    [Fact]
    public void SkipMarker_IsRecognisedBeforeABlock()
    {
        var path = Path.Combine(Path.GetTempPath(), $"snippets-{Guid.NewGuid():N}.md");
        File.WriteAllText(path, "<!-- snippet: skip needs a database -->\n\n```csharp\nnot c#\n```\n\n```csharp\nclass A;\n```\n");
        try
        {
            var found = Extract(path).ToList();
            Assert.Equal(2, found.Count);
            Assert.Equal("needs a database", found[0].SkipReason);
            Assert.False(found[1].HasSkipMarker);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static IEnumerable<Snippet> Extract(string path)
    {
        var lines = File.ReadAllLines(path);
        var name = Path.GetFileName(path);
        string? pendingReason = null;
        var pending = false;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            var marker = SkipMarker().Match(line);
            if (marker.Success)
            {
                pending = true;
                pendingReason = marker.Groups["reason"].Value.Trim();
                continue;
            }

            if (!line.StartsWith("```", StringComparison.Ordinal))
            {
                // Only blank lines may sit between a marker and its block.
                if (!string.IsNullOrWhiteSpace(line)) { pending = false; pendingReason = null; }
                continue;
            }

            var lang = line[3..].Trim();
            var start = i + 2; // 1-based line of the first code line
            var code = new StringBuilder();
            for (i++; i < lines.Length && !lines[i].StartsWith("```", StringComparison.Ordinal); i++)
                code.AppendLine(lines[i]);

            if (lang == "csharp") yield return new Snippet(name, start, code.ToString(), pendingReason, pending);
            pending = false;
            pendingReason = null;
        }
    }

    private static List<string> Compile(string raw)
    {
        // Placeholders: "..., " in a parameter list, or a lone "..." line.
        var code = Regex.Replace(raw, @"\.\.\.\s*,?[ \t]*", "");
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var unit = CSharpSyntaxTree.ParseText(code, parse).GetCompilationUnitRoot();

        string snippetCode;
        HashSet<string> declared;

        if (unit.Members.Any(static m => m is GlobalStatementSyntax))
        {
            // Statements: wrap in a method. `builder` and `app` are parameters unless the block declares its own.
            var locals = unit.DescendantNodes().OfType<VariableDeclaratorSyntax>().Select(static v => v.Identifier.Text)
                .ToHashSet();
            var parameters = string.Join(", ", new[]
            {
                "string[] args",
                locals.Contains("builder") ? null : "WebApplicationBuilder builder",
                locals.Contains("app") ? null : "WebApplication app"
            }.Where(static p => p is not null));
            var usings = unit.Usings.ToFullString();
            var body = string.Concat(unit.Members.Select(static m => m.ToFullString()));
            snippetCode = $$"""
                            {{usings}}
                            public static class __Fragment
                            {
                                private static string BuildRss(ISiteData data, ISiteLinks links) => "";
                                private static string BuildSitemap(IEnumerable<string> pages) => "";
                                public static async Task Run({{parameters}})
                                {
                            {{body}}
                                }
                            }
                            """;
            declared = ["__Fragment"];
        }
        else
        {
            snippetCode = code;
            declared = unit.DescendantNodes().OfType<BaseTypeDeclarationSyntax>().Select(static t => t.Identifier.Text)
                .Concat(unit.DescendantNodes().OfType<DelegateDeclarationSyntax>().Select(static t => t.Identifier.Text))
                .ToHashSet();
        }

        var stubs = new StringBuilder(Always);
        foreach (var (name, stub) in Stubs)
            if (!declared.Contains(name))
                stubs.AppendLine().AppendLine(stub);

        var trees = new List<SyntaxTree>
        {
            CSharpSyntaxTree.ParseText(Usings, parse),
            CSharpSyntaxTree.ParseText(stubs.ToString(), parse),
            CSharpSyntaxTree.ParseText(snippetCode, parse)
        };

        var compilation = SnapshotCompileHarness.CreateCompilation(string.Empty, string.Empty)
            .RemoveAllSyntaxTrees().AddSyntaxTrees(trees);

        // Report only errors; line numbers are relative to the block's own tree.
        return compilation.GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Location.SourceTree == trees[^1]
                ? $"snippet line {d.Location.GetLineSpan().StartLinePosition.Line + 1}: {d.Id} {d.GetMessage()}"
                : $"(prelude) {d.Id} {d.GetMessage()}")
            .Distinct()
            .ToList();
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Bevel.slnx")))
                return dir.FullName;
        throw new InvalidOperationException("Bevel.slnx not found above the test output directory.");
    }
}
