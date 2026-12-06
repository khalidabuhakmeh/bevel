using System.Diagnostics;
using System.Security.Cryptography;
using Bevel.StructuredData;
using Bevel.StructuredData.Internal;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Tests;

public sealed class ExportValidationTests : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "bevel-sd-" + Guid.NewGuid().ToString("N"))).FullName;
    private readonly CapturingLogger<StructuredDataExportStep> _log = new();

    public void Dispose() { try { Directory.Delete(_root, true); } catch { /* best effort */ } }

    private string Write(string rel, string content, string? root = null)
    {
        var p = Path.Combine(root ?? _root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllText(p, content);
        return p;
    }

    private Task Run(bool validate = true, IJsonLdDocumentRules? rules = null)
    {
        var step = new StructuredDataExportStep(
            Options.Create(new BevelStructuredDataOptions { ValidateExport = validate }),
            rules ?? new NoOpJsonLdDocumentRules(), _log);
        var ctx = new BevelExportContext(_root, "", null, [], null!, null!);
        return step.RunAsync(ctx, CancellationToken.None);
    }

    private async Task<BevelStructuredDataException> Fails()
    {
        var ex = await Assert.ThrowsAsync<BevelStructuredDataException>(() => Run());
        return ex;
    }

    private static string Page(string scriptTag, string body = "{\"@type\":\"Thing\"}") => $"<html><head>{scriptTag}{body}</script></head></html>";

    private static bool TryLink(string link, string target, bool dir)
    {
        try
        {
            if (dir) Directory.CreateSymbolicLink(link, target); else File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return false; }
    }

    private static readonly string Bad = "{not json";

    // ---- V1 ----
    [Fact]
    public async Task Symlinks_are_skipped_and_targets_never_read()
    {
        using var outside = new TempDir();
        var outFile = Write("evil.html", Page("<script type=\"application/ld+json\">", Bad), outside.Path);
        var outSub = Path.Combine(outside.Path, "sub");
        Write("x.html", Page("<script type=\"application/ld+json\">", Bad), outSub);
        Write("ok.html", Page("<script type=\"application/ld+json\">"));
        Directory.CreateDirectory(Path.Combine(_root, "real"));
        var inFile = Write("real/bad.html", Page("<script type=\"application/ld+json\">", Bad));
        // Links: file link to outside, dir link to outside, and an in-root dir link whose target holds a bad page.
        if (!TryLink(Path.Combine(_root, "link.html"), outFile, false)) return;
        Assert.True(TryLink(Path.Combine(_root, "dirlink"), outSub, true));
        File.Delete(inFile);
        Directory.Delete(Path.Combine(_root, "real"));
        Write("inner/bad.html", Page("<script type=\"application/ld+json\">", Bad));
        Assert.True(TryLink(Path.Combine(_root, "innerlink"), Path.Combine(_root, "inner"), true));
        File.Delete(Path.Combine(_root, "inner", "bad.html"));
        Directory.Delete(Path.Combine(_root, "inner"));
        // innerlink is now dangling and skipped; everything else is clean => passes.
        await Run();
        Assert.DoesNotContain(_log.Messages, m => m.Contains("evil.html") || m.Contains("x.html"));
    }

    [Fact]
    public async Task Symlinked_bad_targets_do_not_fail_the_export()
    {
        using var outside = new TempDir();
        var outFile = Write("evil.html", Page("<script type=\"application/ld+json\">", Bad), outside.Path);
        Write("sub/x.html", Page("<script type=\"application/ld+json\">", Bad), outside.Path);
        Write("ok.html", Page("<script type=\"application/ld+json\">"));
        if (!TryLink(Path.Combine(_root, "link.html"), outFile, false)) return;
        Assert.True(TryLink(Path.Combine(_root, "dirlink"), Path.Combine(outside.Path, "sub"), true));
        await Run();
        Assert.Contains(_log.Messages, m => m.Contains("link.html") && m.Contains("symbolic"));
    }

    // ---- V2 ----
    [Fact]
    public async Task Oversized_file_fails_even_with_malformed_jsonld()
    {
        var pad = new string(' ', (int)JsonLdBlockScanner.MaxFileBytes + 10);
        Write("big.html", Page("<script type=\"application/ld+json\">", Bad) + pad);
        var ex = await Fails();
        Assert.Equal("BEVEL123", ex.Code);
        Assert.Contains("too large", ex.Message);
        Assert.Contains("ValidateExport", ex.Message);
    }

    [Fact]
    public async Task Oversized_block_fails()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">", "{\"a\":\"" + new string('x', 1024 * 1024 + 5) + "\"}"));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task More_than_64_blocks_fails_and_64_pass()
    {
        string Many(int n) => string.Concat(Enumerable.Range(0, n).Select(i => Page("<script type=\"application/ld+json\">", "{\"n\":" + i + "}")));
        Write("ok.html", Many(64));
        await Run();
        Write("many.html", Many(65));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Too_deep_json_fails()
    {
        Write("deep.html", Page("<script type=\"application/ld+json\">", string.Concat(Enumerable.Repeat("[", 100)) + string.Concat(Enumerable.Repeat("]", 100))));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    // ---- V3 detection ----
    [Theory]
    [InlineData("<script type=\"application/ld+json\">")]
    [InlineData("<script id=\"a\" data-x=1 type=\"application/ld+json\" defer>")]
    [InlineData("<script type='application/ld+json'>")]
    [InlineData("<script type=application/ld+json>")]
    [InlineData("<script\n\t  type\n =\r\n 'application/ld+json'\n>")]
    [InlineData("<SCRIPT TYPE=\"APPLICATION/LD+JSON\">")]
    [InlineData("<script type=\"application/ld&#x2B;json\">")]
    [InlineData("<script type=\"application/ld&#43;json\">")]
    [InlineData("<script type=\"application/ld&plus;json\">")]
    [InlineData("<script type=\"application/ld+json; charset=utf-8\">")]
    [InlineData("<script type=\" application/ld+json \">")]
    [InlineData("<script/type=\"application/ld+json\">")]
    [InlineData("<script data-x=\"a>b\" type=\"application/ld+json\">")]
    public async Task Tag_forms_are_detected(string tag)
    {
        Write("a.html", Page(tag, Bad));
        var ex = await Fails();
        Assert.Equal("BEVEL123", ex.Code);
        Assert.Contains("a.html", ex.Message);
    }

    [Theory]
    [InlineData("<script type=\"application/ld&#x2Bjson\">")]
    [InlineData("<script type=\"application/ld&#43json\">")]
    [InlineData("<script type=\"application/ld&plusjson\">")]
    [InlineData("<script type=\"text/javascript&amp\">")]
    [InlineData("<script type=\"text/javascript&amp;\">")]
    [InlineData("<script type=\"text/javascript&bogus;\">")]
    public async Task Undecodable_type_entities_fail_closed(string tag)
    {
        Write("a.html", Page(tag, "{}"));
        var ex = await Fails();
        Assert.Equal("BEVEL123", ex.Code);
        Assert.Contains("a.html", ex.Message);
    }

    [Theory]
    [InlineData("<script type=\"application/ld&#x2B;json\">")]
    public async Task Decodable_entity_still_selects_block(string tag)
    {
        Write("a.html", Page(tag, Bad));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Theory]
    [InlineData("<script type=\"text/javascript\">")]
    [InlineData("<script type=\"application/ld+jsonx\">")]
    [InlineData("<script>")]
    [InlineData("<scripts type=\"application/ld+json\">")]
    public async Task Other_scripts_are_not_validated(string tag)
    {
        Write("a.html", Page(tag, Bad));
        await Run();
    }

    [Fact]
    public async Task Script_inside_html_comment_is_still_detected_documented_behavior()
    {
        // Conservative: comments are not parsed, so a commented-out block is validated like a live one.
        Write("a.html", "<!-- <script type=\"application/ld+json\">" + Bad + "</script> -->");
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Malformed_json_fails_and_valid_passes()
    {
        Write("ok.html", Page("<script type=\"application/ld+json\">"));
        await Run();
        Write("bad.html", Page("<script type=\"application/ld+json\">", Bad));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Raw_html_comment_inside_block_fails()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">", "{\"a\":\"<!--\"}"));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Unterminated_block_fails()
    {
        Write("a.html", "<script type=\"application/ld+json\">{\"a\":1}");
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Tag_over_4KB_followed_by_malformed_body_fails()
    {
        Write("a.html", Page("<script data-x=\"" + new string('a', 5000) + "\" type=\"application/ld+json\">", Bad));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Tag_with_more_than_32_attributes_fails()
    {
        var attrs = string.Join(' ', Enumerable.Range(0, 33).Select(i => "a" + i + "=1"));
        Write("a.html", Page("<script " + attrs + " type=\"application/ld+json\">", Bad));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Tag_with_32_attributes_is_accepted_and_still_validated()
    {
        var attrs = string.Join(' ', Enumerable.Range(0, 31).Select(i => "a" + i + "=1"));
        Write("a.html", Page("<script " + attrs + " type=\"application/ld+json\">"));
        await Run();
    }

    [Fact]
    public async Task Unterminated_script_at_eof_fails()
    {
        Write("a.html", "<html><script type=\"application/ld+json\"");
        Assert.Equal("BEVEL123", (await Fails()).Code);
        Write("b.html", "<html><script");
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Pathological_input_is_linear_and_fails_closed()
    {
        // Load-insensitive linearity check: 4x the input should take roughly 4x the time (quadratic would be ~16x).
        // Best of three per size filters GC/JIT/scheduler spikes on busy CI runners (a single 70 ms stall once failed
        // the ratio); a quadratic scan stays slow on every attempt. The absolute bound is only a hang guard.
        Write("a.html", string.Concat(Enumerable.Repeat("<script ", 25_000)));
        var small = await BestOfThree("BEVEL123");
        Write("a.html", string.Concat(Enumerable.Repeat("<script ", 100_000)));
        var large = await BestOfThree("BEVEL123");
        Assert.True(large < TimeSpan.FromSeconds(30), $"took {large}");
        Assert.True(large.TotalMilliseconds < Math.Max(small.TotalMilliseconds, 5) * 10, $"not linear: {small} -> {large}");
    }

    private async Task<TimeSpan> BestOfThree(string code)
    {
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var t = await TimeFailure(code);
            if (t < best) best = t;
        }

        return best;
    }

    [Fact]
    public async Task Pathological_quotes_and_tags_complete_quickly()
    {
        Write("a.html", string.Concat(Enumerable.Repeat("<script a=\"", 100_000)));
        Write("b.html", string.Concat(Enumerable.Repeat("<script type=application/ld+json>", 5_000)));
        var sw = Stopwatch.StartNew();
        await Fails();
        // Hang guard only (linearity is asserted above); generous so a busy CI runner cannot flake it.
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), $"took {sw.Elapsed}");
    }

    private async Task<TimeSpan> TimeFailure(string code)
    {
        var sw = Stopwatch.StartNew();
        var ex = await Fails();
        sw.Stop();
        Assert.Equal(code, ex.Code);
        return sw.Elapsed;
    }

    // ---- BEVEL122 / hook ----
    [Fact]
    public async Task Duplicate_id_with_different_content_is_BEVEL122()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">", "{\"@graph\":[{\"@id\":\"https://e.com/#a\",\"name\":\"A\"}]}")
            + Page("<script type=\"application/ld+json\">", "{\"@id\":\"https://e.com/#a\",\"name\":\"B\"}"));
        Assert.Equal("BEVEL122", (await Fails()).Code);
    }

    private const string Ld = "<script type=\"application/ld+json\">";

    [Fact]
    public async Task Nested_conflicting_author_with_same_id_is_BEVEL122()
    {
        Write("a.html", Page(Ld, "{\"@type\":\"Article\",\"author\":{\"@type\":\"Person\",\"@id\":\"https://e.com/#p\",\"name\":\"A\"}}")
            + Page(Ld, "{\"@type\":\"Article\",\"publisher\":{\"@id\":\"https://e.com/#p\",\"@type\":\"Person\",\"name\":\"B\"}}"));
        Assert.Equal("BEVEL122", (await Fails()).Code);
    }

    [Fact]
    public async Task Nested_identical_duplicates_ignoring_whitespace_and_order_are_allowed()
    {
        Write("a.html", Page(Ld, "{\"author\":{\"@type\":\"Person\",\"@id\":\"https://e.com/#p\",\"name\":\"A\"}}")
            + Page(Ld, "{\"x\":[ { \"name\" : \"A\",\n \"@id\":\"https://e.com/#p\", \"@type\":\"Person\" } ]}"));
        await Run();
    }

    [Fact]
    public async Task Nested_place_in_event_conflicting_with_top_level_place_is_BEVEL122()
    {
        Write("a.html", Page(Ld, "{\"@type\":\"Place\",\"@id\":\"https://e.com/#v\",\"name\":\"Hall\"}")
            + Page(Ld, "{\"@type\":\"Event\",\"location\":{\"@type\":\"Place\",\"@id\":\"https://e.com/#v\",\"name\":\"Other\"}}"));
        Assert.Equal("BEVEL122", (await Fails()).Code);
    }

    [Fact]
    public async Task Bare_id_references_are_ignored()
    {
        Write("a.html", Page(Ld, "{\"@id\":\"https://e.com/#p\",\"name\":\"A\",\"x\":{\"@id\":\"https://e.com/#p\"}}"));
        await Run();
    }

    [Fact]
    public async Task Two_marked_structured_data_blocks_are_BEVEL123()
    {
        const string m = "<script type=\"application/ld+json\" data-bevel-structured-data>";
        Write("a.html", Page(m) + Page(m));
        var ex = await Fails();
        Assert.Equal("BEVEL123", ex.Code);
        Assert.Contains("more than one <StructuredData /> graph", ex.Message);
    }

    [Fact]
    public async Task One_marked_and_unmarked_blocks_pass()
    {
        Write("a.html", Page("<script type=\"application/ld+json\" data-bevel-structured-data>") + Page(Ld) + Page(Ld));
        await Run();
    }

    [Theory]
    [InlineData("<script data-bevel-structured-data type=\"application/ld+json\">")]
    [InlineData("<script type='application/ld+json' DATA-BEVEL-STRUCTURED-DATA=\"\">")]
    [InlineData("<SCRIPT nonce=x data-bevel-structured-data='' type=application/ld+json>")]
    public async Task Marker_attribute_variants_are_detected(string tag)
    {
        Write("a.html", Page(tag) + Page(tag));
        Assert.Equal("BEVEL123", (await Fails()).Code);
    }

    [Fact]
    public async Task Identical_duplicate_id_is_allowed()
    {
        const string node = "{\"@id\":\"https://e.com/#a\",\"name\":\"A\"}";
        Write("a.html", Page("<script type=\"application/ld+json\">", node) + Page("<script type=\"application/ld+json\">", "{\"@graph\":[" + node + "]}"));
        await Run();
    }

    [Fact]
    public async Task Same_id_across_different_pages_is_allowed()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">", "{\"@id\":\"x\",\"name\":\"A\"}"));
        Write("b.html", Page("<script type=\"application/ld+json\">", "{\"@id\":\"x\",\"name\":\"B\"}"));
        await Run();
    }

    [Fact]
    public async Task Rules_hook_is_invoked_and_its_errors_fail()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">"));
        var ex = await Assert.ThrowsAsync<BevelStructuredDataException>(() => Run(rules: new FakeRules()));
        Assert.Equal("BEVEL120", ex.Code);
    }

    private sealed class FakeRules : IJsonLdDocumentRules
    {
        public IEnumerable<StructuredDataIssue> Check(System.Text.Json.JsonElement root) =>
            [new StructuredDataIssue("BEVEL120", IssueSeverity.Error, "bad node.")];
    }

    [Fact]
    public async Task Warnings_do_not_fail()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">"));
        await Run(rules: new WarnRules());
        Assert.Contains(_log.Levels, l => l == LogLevel.Warning);
    }

    private sealed class WarnRules : IJsonLdDocumentRules
    {
        public IEnumerable<StructuredDataIssue> Check(System.Text.Json.JsonElement root) =>
            [new StructuredDataIssue("BEVEL121", IssueSeverity.Warning, "missing property.")];
    }

    // ---- options / misc ----
    [Fact]
    public async Task ValidateExport_false_skips()
    {
        Write("a.html", Page("<script type=\"application/ld+json\">", Bad));
        await Run(validate: false);
    }

    [Fact]
    public async Task Clean_export_passes()
    {
        Write("index.html", Page("<script type=\"application/ld+json\">"));
        Write("sub/page.htm", "<html>no jsonld</html>");
        Write("style.css", "<script type=\"application/ld+json\">{bad");
        await Run();
    }

    [Fact]
    public async Task Files_are_never_modified()
    {
        var a = Write("a.html", Page("<script type=\"application/ld+json\">", Bad));
        var b = Write("b.html", Page("<script type=\"application/ld+json\">"));
        var before = (Hash(a), Hash(b));
        await Fails();
        Assert.Equal(before, (Hash(a), Hash(b)));
    }

    private static string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));

    [Fact]
    public async Task Logs_and_exception_contain_no_raw_line_breaks_from_crafted_names()
    {
        string name;
        try { name = "evil\r\nERROR forged\u2028x.html"; Write(name, Page("<script type=\"application/ld+json\">", Bad)); }
        catch (Exception e) when (e is IOException or ArgumentException) { name = "evil\nforged.html"; Write(name, Page("<script type=\"application/ld+json\">", Bad)); }
        var ex = await Fails();
        foreach (var s in _log.Messages.Concat(_log.Args).Append(ex.Message))
        {
            Assert.DoesNotContain('\r', s);
            Assert.DoesNotContain('\n', s);
            Assert.DoesNotContain('\u2028', s);
        }

        Assert.Contains("\\u000A", ex.Message);
    }

    private static string Art(string id, string name) => "{\"@type\":\"Article\",\"@id\":\"" + id + "\",\"headline\":\"" + name + "\"}";

    [Fact]
    public async Task Export_step_logs_and_exception_redact_credential_ids_and_name_no_content()
    {
        // Real rules fire BEVEL121 warnings that label the node by @id; the duplicate (BEVEL122) fails the export.
        const string id = "https://user:secret@example.com/p?token=abc#article";
        Write("a.html", Page("<script type=\"application/ld+json\">", Art(id, "HEADLINE-SENTINEL")) + Page("<script type=\"application/ld+json\">", Art(id, "OTHER-SENTINEL")));
        var step = new StructuredDataExportStep(Options.Create(new BevelStructuredDataOptions()), new JsonLdDocumentRules(), _log);
        var ex = await Assert.ThrowsAsync<BevelStructuredDataException>(() => step.RunAsync(new BevelExportContext(_root, "", null, [], null!, null!), CancellationToken.None));
        Assert.Equal("BEVEL122", ex.Code);
        var all = _log.Messages.Concat(_log.Args).Append(ex.ToString()).ToList();
        Assert.Contains(_log.Messages, m => m.Contains("BEVEL121") && m.Contains("https://***@example.com/p?token=***#article"));
        Assert.All(all, s => { Assert.DoesNotContain("secret", s); Assert.DoesNotContain("abc", s); Assert.DoesNotContain("SENTINEL", s); });
    }

    [Fact]
    public async Task Export_step_caps_long_ids_and_paths_at_200_chars()
    {
        var id = "https://e.com/#" + new string('z', 10_000);
        var file = new string('p', 100) + new string('q', 100) + ".html";
        Write(file, Page("<script type=\"application/ld+json\">", Art(id, "A")) + Page("<script type=\"application/ld+json\">", Art(id, "B")));
        var step = new StructuredDataExportStep(Options.Create(new BevelStructuredDataOptions()), new JsonLdDocumentRules(), _log);
        var ex = await Assert.ThrowsAsync<BevelStructuredDataException>(() => step.RunAsync(new BevelExportContext(_root, "", null, [], null!, null!), CancellationToken.None));
        Assert.Contains(_log.Messages, m => m.Contains("BEVEL121") && m.Contains("…(+"));
        Assert.Contains("…(+", ex.Message); // file path (>200 chars) is capped in the exception
        Assert.DoesNotContain(new string('z', 201), ex.Message);
        Assert.All(_log.Messages.Concat(_log.Args).Append(ex.Message), s => Assert.True(s.Length < 700, s.Length.ToString()));
        Assert.DoesNotContain(_log.Messages.Concat(_log.Args), s => s.Contains(new string('z', 201)));
    }

    [Fact]
    public void Safe_redacts_urls_escapes_and_caps()
    {
        Assert.Equal("https://***@example.com/p?token=***&x=***#article", DiagnosticText.Safe("https://user:secret@example.com/p?token=abc&x=1#article"));
        Assert.StartsWith(new string('a', 200) + "…(+9800 chars)", DiagnosticText.Safe(new string('a', 10_000)));
        Assert.Equal("a\\u000D\\u000A\\u2028b\\u0009", DiagnosticText.Safe("a\r\n\u2028b\t"));
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "bevel-sd-out-" + Guid.NewGuid().ToString("N"))).FullName;
        public void Dispose() { try { Directory.Delete(Path, true); } catch { /* best effort */ } }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public List<string> Messages { get; } = [];
        public List<string> Args { get; } = [];
        public List<LogLevel> Levels { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
            Messages.Add(formatter(state, exception));
            if (state is IEnumerable<KeyValuePair<string, object?>> kv)
                foreach (var p in kv) if (p.Value is string s) Args.Add(s);
        }
    }
}
