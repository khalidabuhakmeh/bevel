using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

/// <summary>Per-type plans (BEVEL092), span-based front matter split, cycle classification and snapshot staging.</summary>
public sealed class PrebuildOptimizationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"bevel-opt-{Guid.NewGuid():N}");
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    // ---- BEVEL092: one test per rule, called repeatedly so cached plans are exercised -----------------------------

    public sealed record Shape(string Req, string? OptRef, int OptDefault = 3, int? OptNullableValue = null);

    public sealed class Members
    {
        public required string MustHave { get; init; }
        public required string? MustHaveNullable { get; init; }
        public string? Plain { get; init; }
    }

    public sealed record WithReference(string Title, [property: Reference("Authors")] string Author);

    public sealed record MarkdownShape(string Slug, string SourcePath, string RawMarkdown, string Title);

    private static readonly IReadOnlyList<ProcessorBinding> NoProcessors = [];

    private static GroupException Fail(Type type, JsonObject obj, bool markdown = false,
        IReadOnlyList<ProcessorBinding>? processors = null)
    {
        return Assert.Throws<GroupException>(() =>
            BevelRequired.Check(type, obj, "D", "'x'", markdown, processors ?? NoProcessors, false));
    }

    private static void Pass(Type type, JsonObject obj, bool markdown = false,
        IReadOnlyList<ProcessorBinding>? processors = null)
    {
        BevelRequired.Check(type, obj, "D", "'x'", markdown, processors ?? NoProcessors, false);
    }

    private static ProcessorBinding Binding(string member) =>
        new(member, member, typeof(string), typeof(string), typeof(object), new object(),
            typeof(object).GetMethod(nameof(ToString))!);

    [Fact]
    public void Rule_ParameterWithoutDefault_NonNullable_IsRequired()
    {
        for (var i = 0; i < 3; i++)
        {
            var ex = Fail(typeof(Shape), new JsonObject());
            Assert.Equal("BEVEL092", ex.Id);
            Assert.Equal(
                "Dataset 'D': 'x': 'Req' is required but missing. Add 'req:' to the data, give the parameter a default value, or make it nullable (string?).",
                ex.Message.Split(" Help: ")[0]);
        }
    }

    [Fact]
    public void Rule_DefaultsAndNullables_AreOptional()
    {
        // OptRef is `string?` without a default: nullable. OptDefault has a default. OptNullableValue is int?.
        for (var i = 0; i < 3; i++) Pass(typeof(Shape), new JsonObject { ["req"] = "x" });
    }

    [Fact]
    public void Rule_RequiredMember_NonNullable_IsRequired_NullableIsNot()
    {
        for (var i = 0; i < 3; i++)
        {
            var ex = Fail(typeof(Members), new JsonObject());
            Assert.Equal(
                "Dataset 'D': 'x': 'MustHave' is required but missing. Add 'mustHave:' to the data, give the member a default value, or make it nullable (string?).",
                ex.Message.Split(" Help: ")[0]);
            Pass(typeof(Members), new JsonObject { ["MUSTHAVE"] = "v" }); // names are case-insensitive
        }
    }

    [Fact]
    public void Rule_ReferenceMembers_AreExempt()
    {
        Pass(typeof(WithReference), new JsonObject { ["title"] = "t" });
        Assert.Contains("'Title'", Fail(typeof(WithReference), new JsonObject()).Message);
    }

    [Fact]
    public void Rule_ProcessedMembers_AreExempt_PerCall()
    {
        Pass(typeof(Shape), new JsonObject(), processors: [Binding("req")]);
        // the plan is per type; exemptions are per call and must not leak into the next one
        Fail(typeof(Shape), new JsonObject());
        Pass(typeof(Shape), new JsonObject(), processors: [Binding("Req")]);
    }

    [Fact]
    public void Rule_MarkdownMembers_AreExempt_OnlyForMarkdown()
    {
        var withTitle = new JsonObject { ["title"] = "t" };
        Pass(typeof(MarkdownShape), withTitle, true);
        var ex = Fail(typeof(MarkdownShape), withTitle);
        Assert.Contains("'Slug', 'SourcePath', 'RawMarkdown' are required but missing", ex.Message);
        Pass(typeof(MarkdownShape), withTitle, true);
    }

    [Fact]
    public void Rule_TypeProcessed_SkipsTheCheck()
    {
        BevelRequired.Check(typeof(Shape), new JsonObject(), "D", "'x'", false, NoProcessors, true);
    }

    public sealed class Processed
    {
        public string NotNull { get; set; } = null!;
        public string? Nullable { get; set; }
        public int Value { get; set; }
        [Reference("Authors")] public string RefMember { get; set; } = null!;
        public string this[int i] => "x";
    }

    [Fact]
    public void CheckProcessed_NonNullableNull_Fails_OthersExempt()
    {
        for (var i = 0; i < 3; i++)
        {
            var ex = Assert.Throws<GroupException>(() =>
                BevelRequired.CheckProcessed(typeof(Processed), new Processed(), "D", "'x'"));
            Assert.Equal("BEVEL092", ex.Id);
            Assert.Equal(
                "Dataset 'D': 'x': 'NotNull' is still null after processors run. Set it in the processor, give it a default value, or make it nullable (for example string?).",
                ex.Message.Split(" Help: ")[0]);
            BevelRequired.CheckProcessed(typeof(Processed), new Processed { NotNull = "v" }, "D", "'x'");
        }
    }

    // ---- processors invoked through delegates ------------------------------------------------------------------------

    public sealed class Doubler : IProcessor<int, int>, IProcessor<int?, string?>
    {
        public int Process(int source) => source * 2;
        string? IProcessor<int?, string?>.Process(int? source) => source?.ToString();
    }

    [Fact]
    public void ProcessorInvoker_CallsThroughDelegate_ValueTypesAndNullables()
    {
        var d = new Doubler();
        var twice = ProcessorInvoker.Create(d, typeof(IProcessor<int, int>).GetMethod("Process")!);
        Assert.Equal(8, twice(4));
        var str = ProcessorInvoker.Create(d, typeof(IProcessor<int?, string?>).GetMethod("Process")!);
        Assert.Equal("5", str(5));
        Assert.Null(str(null));
    }

    // ---- front matter split: identical to the previous line-based implementation -----------------------------------------

    private static (string Yaml, string Body) OldSplit(string raw)
    {
        static bool IsDelimiter(string line) =>
            line.Length >= 3 && line.StartsWith("---", StringComparison.Ordinal) &&
            line.AsSpan(3).IndexOfAnyExcept(" \t") < 0;

        var normalized = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');
        if (!IsDelimiter(lines[0])) return (string.Empty, normalized);
        for (var i = 1; i < lines.Length; i++)
        {
            if (!IsDelimiter(lines[i])) continue;
            return (string.Join('\n', lines[1..i]), string.Join('\n', lines[(i + 1)..]).TrimStart('\n'));
        }

        return (string.Empty, normalized);
    }

    private static readonly MethodInfo Split = typeof(BevelLoaders.MarkdownDataLoader)
        .GetMethod("SplitFrontMatter", BindingFlags.NonPublic | BindingFlags.Static)!;

    private static (string Yaml, string Body) NewSplit(string raw) =>
        ((string, string))Split.Invoke(null, [raw])!;

    [Theory]
    [InlineData("")]
    [InlineData("---")]
    [InlineData("---\n")]
    [InlineData("---\n---")]
    [InlineData("---\n---\n")]
    [InlineData("---\n\n---\n\n\nbody")]
    [InlineData("--- \t\na: 1\n---\t \nbody\n")]
    [InlineData("---\r\na: 1\r\n---\r\nbody\r\nmore")]
    [InlineData("---\ra: 1\r---\rbody")]
    [InlineData("---\na: 1\n")]
    [InlineData("---\na: 1\n--- x\nbody")]
    [InlineData("body\n---\na: 1\n---\n")]
    [InlineData("----\na: 1\n----\n")]
    [InlineData("\n---\na: 1\n---\n")]
    public void SplitFrontMatter_MatchesPreviousBehaviour(string raw)
    {
        Assert.Equal(OldSplit(raw), NewSplit(raw));
    }

    [Fact]
    public void SplitFrontMatter_Fuzz_MatchesPreviousBehaviour()
    {
        string[] atoms = ["-", "--", "---", "\n", "\r", "\r\n", " ", "\t", "a", "b: 1", "x"];
        var rng = new Random(1234);
        for (var n = 0; n < 20000; n++)
        {
            var raw = string.Concat(Enumerable.Range(0, rng.Next(0, 12)).Select(_ => atoms[rng.Next(atoms.Length)]));
            Assert.Equal(OldSplit(raw), NewSplit(raw));
        }
    }

    [Fact]
    public async Task SharedYamlDeserializer_IsSafeForConcurrentUse()
    {
        var docs = Enumerable.Range(0, 16).Select(i => $"title: T{i}\ntags:\n  - a{i}\n  - b{i}\nmeta:\n  n: {i}\n")
            .ToArray();
        var bad = new ConcurrentBag<string>();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (var n = 0; n < 300; n++)
            {
                var i = (n + t) % docs.Length;
                var obj = BevelLoaders.MarkdownDataLoader.ParseFrontMatter(docs[i]);
                if (obj["title"]?.ToString() != $"T{i}" || obj["tags"]![1]!.ToString() != $"b{i}" ||
                    obj["meta"]!["n"]!.ToString() != i.ToString())
                    bad.Add(obj.ToJsonString());
            }
        }, Ct)));
        Assert.Empty(bad);
    }

    // ---- BEVEL051 classification --------------------------------------------------------------------------------------

    [Fact]
    public void IsCycle_RecognizesSystemTextJsonCycleAndDepthFailures()
    {
        var opts = new JsonSerializerOptions { MaxDepth = 8 };

        var cyclic = new Node { Name = "a" };
        cyclic.Next = cyclic;
        var cycle = Assert.ThrowsAny<Exception>(() => JsonSerializer.SerializeToUtf8Bytes(cyclic, opts));
        Assert.True(PrebuildSerialization.IsCycle(cycle), cycle.Message);

        var deep = new Node { Name = "root" };
        var cur = deep;
        for (var i = 0; i < 20; i++) cur = cur.Next = new Node { Name = i.ToString() };
        var tooDeep = Assert.ThrowsAny<Exception>(() => JsonSerializer.SerializeToUtf8Bytes(deep, opts));
        Assert.True(PrebuildSerialization.IsCycle(tooDeep), tooDeep.Message);

        var json = JsonSerializer.SerializeToUtf8Bytes(deep, new JsonSerializerOptions { MaxDepth = 64 });
        var read = Assert.ThrowsAny<Exception>(() => JsonSerializer.Deserialize<Node>(json.AsSpan(), opts));
        Assert.True(PrebuildSerialization.IsCycle(read), read.Message);
    }

    [Fact]
    public void IsCycle_IgnoresUnrelatedExceptions_EvenWhenTheyMentionDepth()
    {
        Assert.False(PrebuildSerialization.IsCycle(new InvalidOperationException("the depth of the well is unknown")));
        Assert.False(PrebuildSerialization.IsCycle(new JsonException("bicycle")));
        Assert.False(PrebuildSerialization.IsCycle(new NotSupportedException("cycle")));
        Assert.False(
            PrebuildSerialization.IsCycle(new InvalidOperationException("outer", new FormatException("depth"))));
    }

    public sealed class Node
    {
        public string Name { get; set; } = "";
        public Node? Next { get; set; }
    }

    // ---- snapshot staging --------------------------------------------------------------------------------------------

    private const string Models = """
                                  namespace Snap;

                                  [DataSource("Authors", "Content/authors.json")]
                                  public sealed record Author(string Id, string Name);
                                  """;

    private const string BrokenModels = """
                                        namespace Snap;

                                        public interface IShape { string Kind { get; } }
                                        public sealed record Circle(string Kind) : IShape;
                                        public sealed record Shapes(string Name, IShape Shape);

                                        [DataSource("Authors", "Content/authors.json")]
                                        public sealed record Author(string Id, string Name);

                                        [DataSource("Zeta", "Content/zeta.json")]
                                        public sealed record Zeta(string Id);

                                        [DataSet("Shapes")]
                                        public sealed class ShapesLoader : IBevelDataLoader<IReadOnlyList<Shapes>>
                                        {
                                            public string Name => "Shapes";
                                            public Task<IReadOnlyList<Shapes>> LoadAsync(BevelLoadContext c, CancellationToken ct = default)
                                                => Task.FromResult<IReadOnlyList<Shapes>>([new("a", new Circle("c"))]);
                                        }
                                        """;

    private Task<PrebuildResult> RunAsync(string models)
    {
        var file = Path.Combine(_dir, "Data", "Models.cs");
        File.WriteAllText(file, models);
        return PrebuildEngine.RunAsync(new PrebuildOptions
        {
            ProjectDirectory = _dir,
            OutputDirectory = Path.Combine(_dir, "obj"),
            RootNamespace = "Snap",
            SourceFiles = [file]
        }, Ct);
    }

    [Fact]
    public async Task Snapshots_FailedValidation_LeavesPreviousResourcesUntouched_AndNoStaging()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), """[{"id":"a","name":"A"}]""", Ct);
        var ok = await RunAsync(Models);
        var data = Path.Combine(Path.GetDirectoryName(ok.GeneratedFilePath)!, "data");
        var resource = Directory.GetFiles(data, "*.json").Single();
        var before = await File.ReadAllBytesAsync(resource, Ct);
        var stamp = File.GetLastWriteTimeUtc(resource);

        // Authors changes and validates; a later dataset fails. The Authors resource must not be replaced.
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "authors.json"), """[{"id":"a","name":"B"}]""", Ct);
        await File.WriteAllTextAsync(Path.Combine(_dir, "Content", "zeta.json"), """[{"id":"z"}]""", Ct);
        await Assert.ThrowsAsync<BevelDataGraphException>(() => RunAsync(BrokenModels));

        Assert.Equal(before, await File.ReadAllBytesAsync(resource, Ct));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(resource));
        Assert.Empty(Directory.GetDirectories(data));
    }

    [Fact]
    public async Task Snapshots_Unchanged_KeepTimestamps_Changed_AreReplaced()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "Content"));
        Directory.CreateDirectory(Path.Combine(_dir, "Data"));
        var authors = Path.Combine(_dir, "Content", "authors.json");
        await File.WriteAllTextAsync(authors, """[{"id":"a","name":"A"}]""", Ct);
        var first = await RunAsync(Models);
        var resource = Directory
            .GetFiles(Path.Combine(Path.GetDirectoryName(first.GeneratedFilePath)!, "data"), "*.json").Single();
        File.SetLastWriteTimeUtc(resource, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        await RunAsync(Models);
        Assert.Equal(new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(resource));

        await File.WriteAllTextAsync(authors, """[{"id":"a","name":"Z"}]""", Ct);
        var again = await RunAsync(Models);
        Assert.True(again.Regenerated);
        Assert.Contains("\"Z\"", await File.ReadAllTextAsync(resource, Ct));
        Assert.True(File.GetLastWriteTimeUtc(resource) > new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
    }
}
