using System.Text.Json.Nodes;
using Bevel.Toml;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Toml.Tests;

public sealed class TomlFormatReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bevel-toml-" + Guid.NewGuid().ToString("N"));

    public TomlFormatReaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private JsonObject Read(string text)
    {
        var ctx = new BevelLoadContext(_dir);
        return (JsonObject)new TomlFormatReader().Read(new BevelFormatSource(Path.Combine(_dir, "f.toml"), text, ctx))!;
    }

    [Fact]
    public void ScalarsAndNestedTables()
    {
        var o = Read("title = \"x\"\nn = 3\nf = 1.5\nok = true\n[a.b]\nc = 1\n");
        Assert.Equal("x", (string)o["title"]!);
        Assert.Equal(3L, (long)o["n"]!);
        Assert.Equal(1.5, (double)o["f"]!);
        Assert.True((bool)o["ok"]!);
        Assert.Equal(1L, (long)o["a"]!["b"]!["c"]!);
    }

    [Fact]
    public void InlineTable()
    {
        var o = Read("p = { x = 1, y = \"two\" }\n");
        Assert.Equal(1L, (long)o["p"]!["x"]!);
        Assert.Equal("two", (string)o["p"]!["y"]!);
    }

    [Fact]
    public void ArrayOfTables()
    {
        var o = Read("[[items]]\nname = \"a\"\n[[items]]\nname = \"b\"\n[items.sub]\nk = 1\n");
        var items = (JsonArray)o["items"]!;
        Assert.Equal(2, items.Count);
        Assert.Equal("a", (string)items[0]!["name"]!);
        Assert.Equal(1L, (long)items[1]!["sub"]!["k"]!);
    }

    [Fact]
    public void OnlyArrayOfTables_YieldsObjectWithArray()
    {
        var o = Read("[[items]]\nid = 1\n[[items]]\nid = 2\n");
        Assert.Single(o);
        Assert.Equal(2, ((JsonArray)o["items"]!).Count);
    }

    [Fact]
    public void MixedArray()
    {
        var a = (JsonArray)Read("m = [1, \"two\", [3], { k = 4 }]\n")["m"]!;
        Assert.Equal(4, a.Count);
        Assert.Equal(1L, (long)a[0]!);
        Assert.Equal("two", (string)a[1]!);
        Assert.Equal(3L, (long)((JsonArray)a[2]!)[0]!);
        Assert.Equal(4L, (long)a[3]!["k"]!);
    }

    [Fact]
    public void DateTimes_AreIsoStrings()
    {
        var o = Read("a = 1979-05-27T07:32:00Z\nb = 1979-05-27T07:32:00-08:00\nc = 1979-05-27T07:32:00\nd = 1979-05-27\ne = 07:32:00\nf = 1979-05-27T07:32:00.123Z\n");
        Assert.Equal("1979-05-27T07:32:00Z", (string)o["a"]!);
        Assert.Equal("1979-05-27T07:32:00-08:00", (string)o["b"]!);
        Assert.Equal("1979-05-27T07:32:00", (string)o["c"]!);
        Assert.Equal("1979-05-27", (string)o["d"]!);
        Assert.Equal("07:32:00", (string)o["e"]!);
        Assert.Equal("1979-05-27T07:32:00.123Z", (string)o["f"]!);
    }

    [Fact]
    public void MultilineStrings()
    {
        var o = Read("a = \"\"\"\nline1\nline2\"\"\"\nb = '''\nraw\\n'''\n");
        Assert.Equal("line1\nline2", ((string)o["a"]!).Replace("\r", ""));
        Assert.Equal("raw\\n", ((string)o["b"]!).Replace("\r", ""));
    }

    [Fact]
    public void BomStrippedText_Parses() => Assert.Equal(1L, (long)Read("a = 1\n")["a"]!);

    [Fact]
    public void MalformedKey_ReportsOneBasedPosition()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Read("a = 1\nb c = 2\n"));
        Assert.Equal(2, ex.Line);
        Assert.True(ex.Column >= 1, "column " + ex.Column);
    }

    [Fact]
    public void FirstLineError_IsLineOne()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Read("= 1\n"));
        Assert.Equal(1, ex.Line);
        Assert.Equal(1, ex.Column);
    }

    [Fact]
    public void DuplicateKey_Throws()
    {
        var ex = Assert.Throws<BevelFormatException>(() => Read("a = 1\nb = 2\na = 3\n"));
        Assert.Equal(3, ex.Line);
    }

    [Theory]
    [InlineData("x = 1\nv = nan\n", "v")]
    [InlineData("# v = nan\nv = -inf\n", "v")]
    [InlineData("[a.b]\nv = inf\n", "a.b.v")]
    [InlineData("list = [\n  1.0,\n  nan,\n]\n", "list[1]")]
    [InlineData("[[t]]\nx = 1\n[[t]]\nx = -nan\n", "t[1].x")]
    public void NanAndInf_Rejected_WithKeyPathNotWrongLine(string text, string path)
    {
        var ex = Assert.Throws<BevelFormatException>(() => Read(text));
        Assert.Contains($"'{path}'", ex.Message);
        Assert.Equal(0, ex.Line);
    }

    [Fact]
    public void AddBevelToml_Twice_KeepsOneReader()
    {
        var s = new ServiceCollection();
        s.AddBevelToml().AddBevelToml();
        Assert.Single(s, d => d.ServiceType == typeof(IBevelFormatReader));
        Assert.Contains(".toml", s.BuildServiceProvider().GetServices<IBevelFormatReader>().Single().Extensions);
    }
}
