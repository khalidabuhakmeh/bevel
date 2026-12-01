using Bevel.Prebuild;
using Xunit;

namespace Bevel.Tests;

public sealed class DiagnosticLinksTests
{
    [Theory]
    [InlineData("BEVEL012", "https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel012/")]
    [InlineData("BEVEL097", "https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel097/")]
    public void For_BevelCode_IsLowercaseUrlWithTrailingSlash(string id, string url)
    {
        Assert.Equal(url, DiagnosticLinks.For(id));
    }

    [Theory]
    [InlineData("DOCS001")]
    [InlineData("BEVELLOG")]
    [InlineData("BEVEL12")]
    [InlineData(null)]
    public void For_OtherCodes_HasNoLink(string? id)
    {
        Assert.Null(DiagnosticLinks.For(id));
    }

    [Fact]
    public void Append_IsIdempotent()
    {
        var once = DiagnosticLinks.Append("Something is wrong.", "BEVEL012");
        Assert.Equal(
            "Something is wrong. Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel012/", once);
        Assert.Equal(once, DiagnosticLinks.Append(once, "BEVEL012"));
        Assert.Equal("x", DiagnosticLinks.Append("x", "DOCS001"));
    }

    [Fact]
    public void Append_InnerMessageWithHelp_AddsNoSecondHelp()
    {
        var msg = "Failed to create processor 'X': error BEVELMD001: nope. Help: https://x/";
        var result = DiagnosticLinks.Append(msg, "BEVEL086");
        Assert.Equal(msg, result);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(result, "Help:"));
        var diag = new BevelDiagnostic("BEVEL086", true, msg).ToString();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(diag, "Help:"));
    }

    [Fact]
    public void Append_PlainInnerMessage_GetsBevelHelp()
    {
        var diag = new BevelDiagnostic("BEVEL086", true, "Failed to create processor 'X': boom").ToString();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(diag, "Help:"));
        Assert.EndsWith("/reference/diagnostics/bevel086/", diag);
    }

    [Fact]
    public void GroupException_MessageEndsWithHelpUrl_AndKeepsId()
    {
        var ex = new GroupException("BEVEL062", "Group 'X' failed.");
        Assert.Equal("BEVEL062", ex.Id);
        Assert.EndsWith("Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel062/", ex.Message);
    }

    [Theory]
    [InlineData(null, 0, "BevelPrebuild: error BEVEL012: Duplicate. Help: ")]
    [InlineData("Data/a.md", 0, "Data/a.md: error BEVEL012: Duplicate. Help: ")]
    [InlineData("Data/a.md", 7, "Data/a.md(7,1): error BEVEL012: Duplicate. Help: ")]
    public void PrebuildDiagnostic_KeepsMsBuildPrefix_AndPutsUrlLast(string? file, int line, string prefix)
    {
        var text = new BevelDiagnostic("BEVEL012", true, "Duplicate.", file, line).ToString();
        Assert.Equal(prefix + "https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel012/", text);
        // Still canonical (parseable).
        Assert.True(BevelDiagnostic.IsCanonical(text));
    }

    [Fact]
    public void PrebuildDiagnostic_AlreadyLinkedMessage_IsNotLinkedTwice()
    {
        var ex = new GroupException("BEVEL062", "Boom.");
        var text = new BevelDiagnostic("BEVEL062", true, ex.Message).ToString();
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "https://"));
    }

    [Fact]
    public void ProcessorDefinedCodes_GetNoLink()
    {
        var text = new BevelDiagnostic("DOCS001", false, "Long description.", "a.md", 3, 1).ToString();
        Assert.Equal("a.md(3,1): warning DOCS001: Long description.", text);
    }
}
