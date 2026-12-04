using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Bevel.StructuredData;
using Bevel.StructuredData.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bevel.StructuredData.Tests;

public class JsonLdSerializerTests
{
    public static readonly string[] Evil =
    [
        "</script>", "</SCRIPT ", "<!--", "<script", "\"", "'", "&", "\u2028", "\u2029", "😀 héllo 日本", "a\\b\n\t", "--><script>alert(1)</script>",
    ];

    private static void AssertSafe(string json)
    {
        foreach (var c in "<>&\u2028\u2029") Assert.DoesNotContain(c, json);
    }

    public static IEnumerable<object[]> EvilData() => Evil.Select(e => new object[] { e });

    [Theory, MemberData(nameof(EvilData))]
    public void ValuesKeysAndExtraKeysAreEscapedAndRoundTrip(string evil)
    {
        var dict = new Dictionary<string, object?>
        {
            [evil] = evil,
            ["nested"] = new { prop = evil, list = new[] { evil } },
            ["anon"] = new Dictionary<string, object?> { [evil + "k"] = evil },
        };
        var json = JsonLdSerializer.Serialize(dict);
        AssertSafe(json);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(evil, root.GetProperty(evil).GetString());
        Assert.Equal(evil, root.GetProperty("nested").GetProperty("prop").GetString());
        Assert.Equal(evil, root.GetProperty("nested").GetProperty("list")[0].GetString());
        Assert.Equal(evil, root.GetProperty("anon").GetProperty(evil + "k").GetString());
    }

    private sealed class RawConverter : JsonConverter<Raw>
    {
        public override Raw Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, Raw value, JsonSerializerOptions o) =>
            writer.WriteRawValue("\"" + value.Text + "\"");
    }

    [JsonConverter(typeof(RawConverter))]
    private sealed record Raw(string Text);

    [Fact]
    public void RawConverterOutputIsEscaped()
    {
        var json = JsonLdSerializer.Serialize(new { x = new Raw("</script>\u2028&") });
        AssertSafe(json);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("</script>\u2028&", doc.RootElement.GetProperty("x").GetString());
    }

    [Fact]
    public void JsonNodeAndJsonElementInputs()
    {
        var node = new JsonObject { ["a</script>"] = "<b>&" };
        var j1 = JsonLdSerializer.Serialize(node);
        AssertSafe(j1);
        Assert.Equal("<b>&", JsonDocument.Parse(j1).RootElement.GetProperty("a</script>").GetString());
        var el = JsonDocument.Parse("{\"k\":\"</script>\"}").RootElement;
        var j2 = JsonLdSerializer.Serialize(el);
        AssertSafe(j2);
        Assert.Equal("</script>", JsonDocument.Parse(j2).RootElement.GetProperty("k").GetString());
    }

    [Fact]
    public void StringIsAJsonStringLiteralNotRawJson()
    {
        var json = JsonLdSerializer.Serialize("{\"@type\":\"X\"}</script>");
        AssertSafe(json);
        Assert.StartsWith("\"{", json);
        Assert.Equal("{\"@type\":\"X\"}</script>", JsonDocument.Parse(json).RootElement.GetString());
    }

    [Fact]
    public void NullsAreOmittedAndOutputIsCompact()
    {
        Assert.Equal("{\"a\":1}", JsonLdSerializer.Serialize(new { a = 1, b = (string?)null }));
        Assert.Equal("null", JsonLdSerializer.Serialize(null));
    }

    [Fact]
    public void SiteUnsafeRelaxedEscapingDoesNotChangeOutput()
    {
        var services = new ServiceCollection();
        services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping);
        services.Configure<Microsoft.AspNetCore.Mvc.JsonOptions>(o => { });
        var json = JsonLdSerializer.Serialize(new { x = "</script><b>&" });
        AssertSafe(json);
        Assert.Contains("\\u003C/script\\u003E", json);
    }

    private static async Task<string> Render(object? value)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var sp = services.BuildServiceProvider();
        await using var r = new HtmlRenderer(sp, NullLoggerFactory.Instance);
        return await r.Dispatcher.InvokeAsync(async () =>
            (await r.RenderComponentAsync<JsonLd>(ParameterView.FromDictionary(new Dictionary<string, object?> { ["Value"] = value }))).ToHtmlString());
    }

    [Fact]
    public async Task ComponentRendersOneSafeScript()
    {
        var html = await Render(new { name = "</script><script>alert(1)</script>" });
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<script"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "</script>"));
        Assert.StartsWith("<script type=\"application/ld+json\">", html);
        var body = html["<script type=\"application/ld+json\">".Length..^"</script>".Length];
        AssertSafe(body);
        Assert.Equal("</script><script>alert(1)</script>", JsonDocument.Parse(body).RootElement.GetProperty("name").GetString());
    }

    [Fact]
    public async Task NullValueRendersNothing() => Assert.Equal("", await Render(null));
}
