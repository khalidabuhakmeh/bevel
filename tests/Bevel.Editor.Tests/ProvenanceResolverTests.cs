using Bevel.Editor.Internal;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Editor.Tests;

public sealed class ProvenanceResolverTests
{
    private sealed record Author(string Id, string Name);
    private sealed record Post(string Title, Author Author);
    private sealed record FakeSiteData(IReadOnlyList<Author> Authors, IReadOnlyList<Post> Posts);

    [DataSource("DirectQuotes", "Data/quotes.yml")]
    private sealed record DirectQuote(string Text);

    [Fact]
    public void Resolves_dataset_item_linq_projection_tuple_references_and_explicit_file()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-res-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Data", "Posts"));
            File.WriteAllText(Path.Combine(root, "Data", "authors.yml"), "- id: ada\n  name: Ada\n");
            File.WriteAllText(Path.Combine(root, "Data", "Posts", "one.md"), "---\ntitle: One\n---\nHi\n");
            File.WriteAllText(Path.Combine(root, "Data", "quotes.yml"), "- text: Hello\n");
            File.WriteAllText(Path.Combine(root, "Data", "extra.txt"), "extra");

            var ada = new Author("ada", "Ada");
            var post = new Post("One", ada);
            var siteData = new FakeSiteData([ada], [post]);

            var snapshot = new BevelProvenanceSnapshot(1,
            [
                new BevelDatasetProvenance(
                    "Authors", "yaml", "Data/authors.yml", ["Data/authors.yml"],
                    Items: [new BevelSourceSpan("Data/authors.yml", 1, 2)]),
                new BevelDatasetProvenance(
                    "Posts", "markdown", "Data/Posts/**/*.md", ["Data/Posts/one.md"],
                    Items: [new BevelSourceSpan("Data/Posts/one.md", 1, null)],
                    References: [new BevelReferenceLink("Author", "Authors")])
            ]);

            var store = new EditorProvenanceStore(root, new ServiceCollection().BuildServiceProvider(), [], null);
            store.SeedForTesting(snapshot, siteData);

            // 1. Whole dataset list
            var listRegion = store.Resolve(siteData.Authors, typeof(IReadOnlyList<Author>), null, null);
            Assert.NotNull(listRegion);
            Assert.Equal("Data/authors.yml", listRegion.Primary.Path);

            // 2. Single item + [Reference] link surfaces referenced file as secondary
            var postRegion = store.Resolve(post, typeof(Post), null, null);
            Assert.NotNull(postRegion);
            Assert.Equal("Data/Posts/one.md", postRegion.Primary.Path);
            var sec = Assert.Single(postRegion.Secondary!);
            Assert.Equal("Data/authors.yml", sec.Path);
            Assert.Equal("ref:Author", sec.Role);
            Assert.Equal(1, sec.StartLine);
            Assert.Equal(2, sec.EndLine);

            // 3. LINQ projection (new IEnumerable reference)
            var slice = siteData.Authors.Where(a => a.Id == "ada").ToList();
            var sliceRegion = store.Resolve(slice, typeof(List<Author>), null, null);
            Assert.NotNull(sliceRegion);
            Assert.Equal("Data/authors.yml", sliceRegion.Primary.Path);

            // 4. Tuple of two models
            var tupleRegion = store.Resolve((post, ada), typeof((Post, Author)), null, "Combined");
            Assert.NotNull(tupleRegion);
            Assert.Equal("Combined", tupleRegion.Label);
            Assert.Equal("Data/Posts/one.md", tupleRegion.Primary.Path);
            Assert.Contains(tupleRegion.Secondary!, s => s.Path == "Data/authors.yml");

            // 5. Explicit File override
            var explicitRegion = store.Resolve(null, typeof(object), "Data/extra.txt", null);
            Assert.NotNull(explicitRegion);
            Assert.Equal("Data/extra.txt", explicitRegion.Primary.Path);
            Assert.True(store.IsAllowlisted("Data/extra.txt"));

            // 6. Reflection fallback for [DataSource] not in sidecar
            var fallbackRegion = store.Resolve(new DirectQuote("Hello"), typeof(DirectQuote), null, null);
            Assert.NotNull(fallbackRegion);
            Assert.Equal("Data/quotes.yml", fallbackRegion.Primary.Path);

            // 7. Blocked / traversal paths are never allowed
            Assert.False(store.TryNormalizeSafeRelativePath("../outside.txt", out _));
            Assert.False(store.TryNormalizeSafeRelativePath("Program.cs", out _));
            Assert.False(store.TryNormalizeSafeRelativePath("appsettings.Development.json", out _));
            Assert.False(store.TryNormalizeSafeRelativePath(".env.local", out _));
            Assert.False(store.TryNormalizeSafeRelativePath(".git/config", out _));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void Invalidates_cached_allowlist_when_data_change_notifier_fires()
    {
        var root = Path.Combine(Path.GetTempPath(), $"bevel-res-reload-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Data"));
            File.WriteAllText(Path.Combine(root, "Data", "a.yml"), "title: A\n");

            var notifier = new BevelDataChangeNotifier();
            var store = new EditorProvenanceStore(root, new ServiceCollection().BuildServiceProvider(), [], null, notifier);
            var snapshot = new BevelProvenanceSnapshot(1,
            [
                new BevelDatasetProvenance("A", "yaml", "Data/a.yml", ["Data/a.yml"])
            ]);
            store.SeedForTesting(snapshot, new object());
            Assert.True(store.IsAllowlisted("Data/a.yml"));

            // Firing the notifier clears cached state so the next access reloads fresh provenance.
            notifier.Notify();
            Assert.False(store.IsAllowlisted("Data/a.yml"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }
}
