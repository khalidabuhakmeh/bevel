using System.Text.Json;
using Bevel.Prebuild;

namespace Bevel.Editor.Tests;

public sealed class PrebuildProvenanceTests
{
    private static IReadOnlyList<string> ReferencePaths()
    {
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "";
        return tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public async Task Development_prebuild_emits_provenance_for_markdown_yaml_json_xml_refs_and_custom_loaders()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-prov-{Guid.NewGuid():N}");
        var outDir = Path.Combine(root, "obj");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Data", "Posts"));
            await File.WriteAllTextAsync(Path.Combine(root, "Data", "authors.yml"),
                """
                - id: ada
                  name: Ada Lovelace
                - id: grace
                  name: Grace Hopper
                """);

            await File.WriteAllTextAsync(Path.Combine(root, "Data", "Posts", "hello.md"),
                """
                ---
                title: Hello
                authorId: ada
                ---
                Body one
                """);
            await File.WriteAllTextAsync(Path.Combine(root, "Data", "Posts", "world.md"),
                """
                ---
                title: World
                authorId: grace
                ---
                Body two
                """);

            await File.WriteAllTextAsync(Path.Combine(root, "Data", "items.json"),
                """
                [
                  {
                    "name": "Alpha"
                  },
                  {
                    "name": "Beta"
                  }
                ]
                """);

            await File.WriteAllTextAsync(Path.Combine(root, "Data", "books.xml"),
                """
                <books>
                  <book title="One" />
                  <book title="Two" />
                </books>
                """);

            await File.WriteAllTextAsync(Path.Combine(root, "Data", "custom.txt"), "hello custom");

            var csFile = Path.Combine(root, "Data", "Models.cs");
            await File.WriteAllTextAsync(csFile,
                """
                using Bevel;

                namespace TestSite;

                [DataSource("Authors", "Data/authors.yml")]
                public sealed record Author(string Id, string Name);

                // Deliberately has NO SourcePath property to prove prebuild sidecar still maps each file.
                [DataSource("Posts", "Data/Posts/**/*.md", OrderBy = "Title asc")]
                public sealed record Post(string Title, string RawMarkdown, [Reference("Authors")] Author Author);

                [DataSource("Items", "Data/items.json")]
                public sealed record JsonItem(string Name);

                [DataSource("Books", "Data/books.xml", Element = "book")]
                public sealed record XmlBook(string Title);

                [DataSet("CustomText")]
                public sealed class CustomLoader : IBevelDataLoader<string>
                {
                    public string Name => "CustomText";
                    public Task<string> LoadAsync(BevelLoadContext context, CancellationToken ct = default)
                        => context.ReadTextAsync("Data/custom.txt", ct);
                }
                """);

            await PrebuildEngine.RunAsync(new PrebuildOptions
            {
                ProjectDirectory = root,
                OutputDirectory = outDir,
                RootNamespace = "TestSite",
                SourceFiles = [csFile],
                ReferencePaths = ReferencePaths(),
                EnvironmentName = "Development"
            });

            var provPath = Path.Combine(outDir, "bevel-provenance.json");
            Assert.True(File.Exists(provPath));

            var snapshot = JsonSerializer.Deserialize<BevelProvenanceSnapshot>(
                await File.ReadAllTextAsync(provPath), BevelProvenanceSnapshot.JsonOptions);
            Assert.NotNull(snapshot);
            Assert.Equal(BevelProvenanceSnapshot.CurrentSchemaVersion, snapshot.SchemaVersion);

            // YAML list with accurate line ranges
            var authors = Assert.Single(snapshot.Datasets, d => d.Name == "Authors");
            Assert.Equal(["Data/authors.yml"], authors.Files);
            Assert.NotNull(authors.Items);
            Assert.Equal(2, authors.Items.Count);
            Assert.Equal("Data/authors.yml", authors.Items[0]!.File);
            Assert.Equal(1, authors.Items[0]!.StartLine);
            Assert.Equal(2, authors.Items[0]!.EndLine);
            Assert.Equal(3, authors.Items[1]!.StartLine);
            Assert.Equal(4, authors.Items[1]!.EndLine);

            // Markdown directory (record has NO SourcePath property) + [Reference] link
            var posts = Assert.Single(snapshot.Datasets, d => d.Name == "Posts");
            Assert.NotNull(posts.Items);
            Assert.Equal(2, posts.Items.Count);
            Assert.Equal("Data/Posts/hello.md", posts.Items[0]!.File);
            Assert.Equal("Data/Posts/world.md", posts.Items[1]!.File);
            var refLink = Assert.Single(posts.References!);
            Assert.Equal("Author", refLink.Member);
            Assert.Equal("Authors", refLink.TargetDataset);

            // JSON array with line ranges
            var items = Assert.Single(snapshot.Datasets, d => d.Name == "Items");
            Assert.NotNull(items.Items);
            Assert.Equal(2, items.Items.Count);
            Assert.Equal(2, items.Items[0]!.StartLine);
            Assert.Equal(4, items.Items[0]!.EndLine);
            Assert.Equal(5, items.Items[1]!.StartLine);
            Assert.Equal(7, items.Items[1]!.EndLine);

            // XML list with line numbers
            var books = Assert.Single(snapshot.Datasets, d => d.Name == "Books");
            Assert.NotNull(books.Items);
            Assert.Equal(2, books.Items.Count);
            Assert.Equal(2, books.Items[0]!.StartLine);
            Assert.Equal(3, books.Items[1]!.StartLine);

            // Custom IBevelDataLoader
            var custom = Assert.Single(snapshot.Datasets, d => d.Name == "CustomText");
            Assert.Equal(["Data/custom.txt"], custom.Files);
            Assert.Equal("Data/custom.txt", custom.Single!.File);

            // Re-running prebuild in Production deletes bevel-provenance.json
            await PrebuildEngine.RunAsync(new PrebuildOptions
            {
                ProjectDirectory = root,
                OutputDirectory = outDir,
                RootNamespace = "TestSite",
                SourceFiles = [csFile],
                ReferencePaths = ReferencePaths(),
                EnvironmentName = "Production",
                Force = true
            });
            Assert.False(File.Exists(provPath));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
