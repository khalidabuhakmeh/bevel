using System.Text.Json.Nodes;
using Bevel.Csv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel.Csv.Tests;

public sealed class CsvFormatReaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "bevel-csv-" + Guid.NewGuid().ToString("N"));

    public CsvFormatReaderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, true);

    private JsonArray Read(string text, Action<BevelCsvOptions>? configure = null, string file = "f.csv")
    {
        var o = new BevelCsvOptions();
        configure?.Invoke(o);
        var ctx = new BevelLoadContext(_dir);
        var reader = new CsvFormatReader(Options.Create(o));
        return (JsonArray)reader.Read(new BevelFormatSource(Path.Combine(_dir, file), text, ctx))!;
    }

    private BevelFormatException Fail(string text, Action<BevelCsvOptions>? configure = null) =>
        Assert.Throws<BevelFormatException>(() => Read(text, configure));

    [Fact]
    public void HappyPath_InfersTypes()
    {
        var a = Read("name,age,price,ok,note\nAda,36,1.5,true,\n");
        var o = (JsonObject)a[0]!;
        Assert.Equal("Ada", (string)o["name"]!);
        Assert.Equal(36L, (long)o["age"]!);
        Assert.Equal(1.5m, (decimal)o["price"]!);
        Assert.True((bool)o["ok"]!);
        Assert.Null(o["note"]);
        Assert.True(o.ContainsKey("note"));
    }

    [Fact]
    public void Tsv_UsesTab()
    {
        var a = Read("a\tb\n1\tx,y\n", file: "f.tsv");
        Assert.Equal("x,y", (string)a[0]!["b"]!);
    }

    [Fact]
    public void QuotedFields_CommasQuotesNewlines()
    {
        var a = Read("a,b\n\"x, y\",\"say \"\"hi\"\"\"\n\"line1\nline2\",z\n");
        Assert.Equal("x, y", (string)a[0]!["a"]!);
        Assert.Equal("say \"hi\"", (string)a[0]!["b"]!);
        Assert.Equal("line1\nline2", (string)a[1]!["a"]!);
    }

    [Fact]
    public void Crlf_And_NoTrailingNewline()
    {
        var a = Read("a,b\r\n1,2\r\n3,4");
        Assert.Equal(2, a.Count);
        Assert.Equal(4L, (long)a[1]!["b"]!);
    }

    [Fact]
    public void TextWithoutBom_ReadsFirstHeaderCleanly()
    {
        var a = Read("name,x\nA,1\n");
        Assert.True(((JsonObject)a[0]!).ContainsKey("name"));
    }

    [Fact]
    public void NoHeader_NamesColumns()
    {
        var a = Read("1,b\n2,c\n", o => o.HasHeaderRecord = false);
        Assert.Equal(2, a.Count);
        Assert.Equal(1L, (long)a[0]!["Column1"]!);
        Assert.Equal("c", (string)a[1]!["Column2"]!);
    }

    [Fact]
    public void InferTypes_KeepsLeadingZeroAndDatesAsStrings()
    {
        var o = (JsonObject)Read("id,d,n,neg,e\n007,2024-01-02,-12,-0.5,1e3\n")[0]!;
        Assert.Equal("007", (string)o["id"]!);
        Assert.Equal("2024-01-02", (string)o["d"]!);
        Assert.Equal(-12L, (long)o["n"]!);
        Assert.Equal(-0.5m, (decimal)o["neg"]!);
        Assert.Equal("1e3", (string)o["e"]!);
    }

    [Fact]
    public void InferTypesOff_AllStrings()
    {
        var o = (JsonObject)Read("a,b,c\n1,true,\n", c => c.InferTypes = false)[0]!;
        Assert.Equal("1", (string)o["a"]!);
        Assert.Equal("true", (string)o["b"]!);
        Assert.Equal("", (string)o["c"]!);
    }

    [Fact]
    public void CustomDelimiter_And_Trim()
    {
        var o = (JsonObject)Read("a ; b\n 1 ; x \n", c => { c.Delimiter = ";"; c.TrimFields = true; })[0]!;
        Assert.Equal(1L, (long)o["a"]!);
        Assert.Equal("x", (string)o["b"]!);
    }

    [Fact]
    public void UnterminatedQuote_ReportsLine()
    {
        var ex = Fail("a,b\n1,2\n3,\"oops\n4,5\n");
        Assert.True(ex.Line >= 3, $"line was {ex.Line}");
    }

    [Fact]
    public void RaggedRow_ReportsLine()
    {
        var ex = Fail("a,b\n1,2\n3\n");
        Assert.Equal(3, ex.Line);
    }

    [Fact]
    public void RaggedRow_AfterMultilineField_ReportsPhysicalLine()
    {
        var ex = Fail("a,b\n\"x\ny\",1\n3\n");
        Assert.Equal(4, ex.Line);
    }

    [Fact]
    public void DuplicateHeader_IsCaseInsensitive()
    {
        var ex = Fail("x\n1\n".Replace("x", "Name,name"));
        Assert.Equal(1, ex.Line);
        Assert.Contains("duplicate", ex.Message);
    }

    [Fact]
    public void DuplicateHeader_Throws()
    {
        var ex = Fail("a,a\n1,2\n");
        Assert.Equal(1, ex.Line);
        Assert.Contains("duplicate", ex.Message);
    }

    [Fact]
    public void EmptyHeader_Throws() => Assert.Contains("empty", Fail("a,,c\n1,2,3\n").Message);

    [Fact]
    public void Empty_File_ReturnsEmptyArray() => Assert.Empty(Read(""));

    [Fact]
    public void AddBevelCsv_Twice_RegistersOnce_AndReads()
    {
        var services = new ServiceCollection();
        services.AddBevelCsv().AddBevelCsv(o => o.TrimFields = true);
        using var sp = services.BuildServiceProvider();
        var registry = sp.GetRequiredService<BevelFormatRegistry>();
        Assert.True(registry.TryGet(".csv", out var reader));
        Assert.True(registry.TryGet(".TSV", out _));
        var ctx = new BevelLoadContext(_dir);
        var a = (JsonArray)reader.Read(new BevelFormatSource(Path.Combine(_dir, "f.csv"), "a\n 1 \n", ctx))!;
        Assert.Equal(1L, (long)a[0]!["a"]!);
    }

    public sealed record Row(string Name, int Age);

    [Fact]
    public async Task Loader_ReadsCsv_And_ReportsBevel099WithLocation()
    {
        File.WriteAllText(Path.Combine(_dir, "ok.csv"), "Name,Age\nAda,36\n");
        File.WriteAllText(Path.Combine(_dir, "bad.csv"), "Name,Age\nAda\n");
        var services = new ServiceCollection().AddBevelCsv();
        using var sp = services.BuildServiceProvider();
        var ctx = new BevelLoadContext(_dir, null, null, sp);
        var ok = await new BevelDataSourceLoader(typeof(Row), new DataSourceAttribute("D", "ok.csv"))
            .LoadAsync(ctx, TestContext.Current.CancellationToken);
        Assert.Equal("Ada", ((IReadOnlyList<Row>)ok!)[0].Name);
        var ex = await Assert.ThrowsAsync<GroupException>(async () =>
            await new BevelDataSourceLoader(typeof(Row), new DataSourceAttribute("D", "bad.csv"))
                .LoadAsync(ctx, TestContext.Current.CancellationToken));
        Assert.Equal("BEVEL099", ex.Id);
        Assert.Contains("line 2", ex.Message);
    }
}
