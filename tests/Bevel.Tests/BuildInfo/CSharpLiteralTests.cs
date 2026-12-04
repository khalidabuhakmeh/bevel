using Bevel.Prebuild.BuildInfo;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace Bevel.Tests.BuildInfo;

public sealed class CSharpLiteralTests
{
    public static TheoryData<string> Inputs() =>
    [
        "\"", "\\", "\\\"", "\"\"\"", "{", "}", "{0}", "{{", "$\"{x}\"", "@\"x\"",
        "a\r\nb", "\0", "\a\b\f\n\r\t\v", "\u2028", "\u2029", "\u0085", "\u001f\u007f\u009f",
        "😀 emoji 🚀",
        "\"); System.Environment.Exit(1); //", "*/ /*", "x\n#error x\ny", "\n#if FOO\n",
        "שלום עולם \u202e rtl", "e\u0301 combining", new string('x', 10_000), "", " ",
        "\\u0022; throw null; //", "\\x41"
    ];

    [Theory]
    [MemberData(nameof(Inputs))]
    public void RoundTripsThroughRoslyn(string input) => AssertRoundTrips(input);

    [Fact]
    public void LoneSurrogates_RoundTrip()
    {
        // Not in the theory data: xunit cannot serialise lone surrogates as test-case ids.
        foreach (var s in new[] { "\uD800", "x\uDC00y", "\uD83D", "\uDE00\uD83D" }) AssertRoundTrips(s);
    }

    private static void AssertRoundTrips(string input)
    {
        var literal = CSharpLiteral.Escape(input);
        var tree = CSharpSyntaxTree.ParseText($"class C {{ string s = {literal}; }}");

        Assert.Empty(tree.GetDiagnostics());
        var tokens = tree.GetRoot().DescendantTokens().Where(t => t.IsKind(SyntaxKind.StringLiteralToken)).ToList();
        var token = Assert.Single(tokens);
        Assert.Equal(input, token.ValueText);
        // Exactly one literal expression, no trivia such as directives or comments leaking out.
        Assert.Single(tree.GetRoot().DescendantNodes().OfType<LiteralExpressionSyntax>());
        Assert.False(tree.GetRoot().ContainsDirectives);
        Assert.DoesNotContain(tree.GetRoot().DescendantTrivia(), t => t.IsKind(SyntaxKind.SingleLineCommentTrivia)
                                                                    || t.IsKind(SyntaxKind.MultiLineCommentTrivia));
    }

    [Fact]
    public void ChecksCompileWithoutDiagnosticsInFullCompilation()
    {
        var literal = CSharpLiteral.Escape("a\"\\\u2028😀\uD800");
        var comp = CSharpCompilation.Create("t", [CSharpSyntaxTree.ParseText($"class C {{ string s = {literal}; }}", cancellationToken: TestContext.Current.CancellationToken)],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        Assert.DoesNotContain(comp.GetDiagnostics(TestContext.Current.CancellationToken), d => d.Severity >= DiagnosticSeverity.Warning && d.Id != "CS0414");
    }

    [Fact]
    public void Null_IsNullKeyword() => Assert.Equal("null", CSharpLiteral.Escape(null));

    [Fact]
    public void Output_IsPrintableAscii_AndRegular()
    {
        var literal = CSharpLiteral.Escape("a\u2028é😀\uD800\"\\\n");
        Assert.All(literal, c => Assert.InRange(c, ' ', '~'));
        Assert.StartsWith("\"", literal);
        Assert.DoesNotContain("@", literal);
        Assert.DoesNotContain("$", literal);
    }

    [Fact]
    public void Escape_Forms()
    {
        Assert.Equal("\"\\uD83D\\uDE00\"", CSharpLiteral.Escape("😀"));
        Assert.Equal("\"\\uD800\"", CSharpLiteral.Escape("\uD800"));
        Assert.Equal("\"\\u2028\"", CSharpLiteral.Escape("\u2028"));
        Assert.Equal("\"\\u0085\"", CSharpLiteral.Escape("\u0085"));
        Assert.Equal("\"\\\\\\\"\"", CSharpLiteral.Escape("\\\""));
    }

    [Fact]
    public void Truncate_DoesNotSplitSurrogatePair()
    {
        var s = new string('a', 199) + "😀" + "tail";
        var t = CSharpLiteral.Truncate(s, 200)!;
        Assert.Equal(199, t.Length);
        Assert.False(char.IsHighSurrogate(t[^1]));
        Assert.Equal("abc", CSharpLiteral.Truncate("abc", 200));
        Assert.Null(CSharpLiteral.Truncate(null, 5));
        Assert.Equal(200, CSharpLiteral.Truncate(new string('a', 500), 200)!.Length);
    }
}
