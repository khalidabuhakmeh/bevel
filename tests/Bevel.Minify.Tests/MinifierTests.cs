using Bevel.Minify.Internal;
using Bevel.Minify.Tests.TestSite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace Bevel.Minify.Tests;

public sealed class MinifierTests
{
    private readonly CollectingLoggerProvider _logs = new();

    private IBevelMinifier Create(Action<BevelMinifyOptions>? configure = null)
    {
        var options = new BevelMinifyOptions();
        configure?.Invoke(options);
        var factory = LoggerFactory.Create(b => b.AddProvider(_logs).SetMinimumLevel(LogLevel.Debug));
        return new NUglifyMinifier(Options.Create(options), factory.CreateLogger<NUglifyMinifier>());
    }

    // ---- basic minification ----

    [Fact]
    public void Css_ShrinksAndStaysValid()
    {
        var r = Create().Minify(SiteTestBase.Samples.Css, BevelMinifyFormat.Css, "site.css");
        Assert.True(r.Minified);
        Assert.True(r.Code.Length < SiteTestBase.Samples.Css.Length);
        Assert.DoesNotContain("a comment", r.Code);
        Assert.DoesNotContain("\n", r.Code);
        Assert.Contains("body{", r.Code);
        Assert.Contains("padding:0", r.Code);
    }

    [Fact]
    public void Js_ShrinksAndStaysValid()
    {
        var r = Create().Minify(SiteTestBase.Samples.Js, BevelMinifyFormat.JavaScript, "app.js");
        Assert.True(r.Minified);
        Assert.True(r.Code.Length < SiteTestBase.Samples.Js.Length);
        Assert.DoesNotContain("// comment", r.Code);
        Assert.Contains("console.log(", r.Code);
    }

    [Fact]
    public void Html_ShrinksWhitespaceAndComments()
    {
        var r = Create().Minify(SiteTestBase.Samples.Html, BevelMinifyFormat.Html, "page.html");
        Assert.True(r.Minified);
        Assert.True(r.Code.Length < SiteTestBase.Samples.Html.Length);
        Assert.DoesNotContain("gone", r.Code);
        Assert.DoesNotContain("\n", r.Code);
        Assert.Contains("Hello world", r.Code);
        Assert.Contains("</body>", r.Code);
        Assert.Contains("</html>", r.Code);
    }

    [Theory]
    [InlineData(BevelMinifyFormat.Css)]
    [InlineData(BevelMinifyFormat.JavaScript)]
    [InlineData(BevelMinifyFormat.Html)]
    public void EmptyOrWhitespace_PassesThrough(BevelMinifyFormat format)
    {
        var r = Create().Minify("  \n ", format, "x");
        Assert.False(r.Minified);
        Assert.Equal("  \n ", r.Code);
    }

    // ---- modern syntax ----

    [Fact]
    public void ModernCss_MinifiesWithKeyTokensOrFallsBackSafely()
    {
        const string css = """
                           @layer base, components;
                           :root { --brand : #336699 ; }
                           @layer base { .card { color : var(--brand) ; background : color-mix(in srgb, red 40%, blue) ; 
                             &:hover { color : red ; } .title { margin : 0 } } }
                           @container (min-width : 400px) { .card { padding : 1rem } }
                           """;
        var r = Create().Minify(css, BevelMinifyFormat.Css, "modern.css");
        if (r.Minified)
        {
            Assert.Contains("@layer", r.Code);
            Assert.Contains("--brand", r.Code);
            Assert.Contains("color-mix(", r.Code);
            Assert.Contains("@container", r.Code);
            Assert.Contains("var(--brand)", r.Code);
        }
        else
        {
            Assert.Equal(css, r.Code);
        }
    }

    [Fact]
    public void ModernCss_UnderWarn_NeverThrows_AndNeverReturnsEmpty()
    {
        var r = Create(o => o.OnError = BevelMinifyErrorPolicy.Warn)
            .Minify(".a { & .b { color : red } } @layer x { .c { color : blue } }", BevelMinifyFormat.Css, "n.css");
        Assert.False(string.IsNullOrWhiteSpace(r.Code));
    }

    [Fact]
    public void ModernJs_OptionalChainingNullishClassesAsync_Minifies()
    {
        const string js = """
                          // modern
                          class Greeter {
                              #name = "x";
                              constructor(name) { this.#name = name ?? "world"; }
                              async greet(user) {
                                  const city = user?.address?.city ?? "nowhere";
                                  const r = await Promise.resolve(city);
                                  return `Hello ${this.#name} from ${r}`;
                              }
                          }
                          export default Greeter;
                          """;
        var r = Create().Minify(js, BevelMinifyFormat.JavaScript, "modern.js");
        Assert.True(r.Minified, string.Join(";", r.Warnings));
        Assert.True(r.Code.Length < js.Length);
        Assert.Contains("?.", r.Code);
        Assert.Contains("??", r.Code);
        Assert.Contains("class ", r.Code);
        Assert.Contains("async ", r.Code);
        Assert.Contains("await ", r.Code);
    }

    // ---- HTML fidelity ----

    private string MinHtml(string html)
    {
        var r = Create().Minify(html, BevelMinifyFormat.Html, "fidelity.html");
        Assert.True(r.Minified, string.Join(";", r.Warnings) + string.Join(";", _logs.Entries.Select(e => e.Message)));
        return r.Code;
    }

    [Fact]
    public void Html_KeepsBodyAndHtmlClosingTags()
    {
        var code = MinHtml("<html><head><title>x</title></head><body><p>one</p><p>two</p></body></html>");
        Assert.Contains("</body>", code);
        Assert.Contains("</html>", code);
        Assert.Contains("</p>", code);
    }

    [Fact]
    public void Html_PreservesPreAndTextareaWhitespace()
    {
        var code = MinHtml("<body>\n  <pre>  a\n    b   c\n</pre>\n  <textarea>\n  keep\n    this\n</textarea>\n</body>");
        Assert.Contains("  a\n    b   c\n", code);
        Assert.Contains("\n  keep\n    this\n", code);
    }

    [Fact]
    public void Html_PreservesHtmxAndAlpineAttributes()
    {
        var code = MinHtml("""
                           <body>
                             <div   hx-get="/items"  hx-target="#list" x-data="{ open: false }" @click="open = !open" :class="{ 'on': open }">
                               <span x-text="open">x</span>
                             </div>
                           </body>
                           """);
        Assert.Contains("hx-get=\"/items\"", code);
        Assert.Contains("hx-target=\"#list\"", code);
        Assert.Contains("x-data=\"{ open: false }\"", code);
        Assert.Contains("@click=\"open = !open\"", code);
        Assert.Contains(":class=", code);
        Assert.Contains("'on': open", code);
        Assert.Contains("x-text=\"open\"", code);
    }

    [Fact]
    public void Html_PreservesInlineSvg()
    {
        var code = MinHtml("""
                           <body>
                             <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
                               <path d="M0 0 L10 10" stroke="red"></path>
                               <circle cx="5" cy="5" r="2" />
                             </svg>
                           </body>
                           """);
        Assert.Contains("<svg", code);
        Assert.Contains("viewBox=\"0 0 10 10\"", code);
        Assert.Contains("d=\"M0 0 L10 10\"", code);
        Assert.Contains("<circle", code);
        Assert.Contains("</svg>", code);
    }

    [Fact]
    public void Html_KeepsJsonLdTypeAttribute_AndContent()
    {
        var code = MinHtml("""
                           <head>
                             <script type="application/ld+json">
                               { "@context": "https://schema.org", "@type": "Article", "headline": "Hi" }
                             </script>
                             <script type="text/template"><div>{{x}}</div></script>
                           </head>
                           <body><p>x</p></body>
                           """);
        Assert.Contains("type=\"application/ld+json\"", code);
        Assert.Contains("\"@type\"", code);
        Assert.Contains("\"headline\"", code);
        Assert.Contains("type=\"text/template\"", code);
    }

    [Fact]
    public void Html_KeepsServerSideIncludeComments_ButDropsOrdinaryComments()
    {
        var code = MinHtml("<body><!--#include virtual=\"/footer.html\" --><!-- ordinary --><p>x</p></body>");
        Assert.Contains("<!--#include virtual=\"/footer.html\" -->", code);
        Assert.DoesNotContain("ordinary", code);
    }

    [Fact]
    public void Html_MinifiesInlineCssAndJs()
    {
        var code = MinHtml("<head><style>\n  a   {  color : red  }\n</style></head><body><script>\n  var   x  =  1 ;\n</script></body>");
        Assert.DoesNotContain("  ", code.Replace("<p>", ""));
        Assert.Contains("a{color:red}", code);
    }

    // ---- error policy ----

    [Theory]
    [InlineData(BevelMinifyFormat.Css, "BEVEL143", ".a { color : red ")]
    [InlineData(BevelMinifyFormat.JavaScript, "BEVEL144", "function ( { var = ;")]
    public void SyntaxError_UnderWarn_LogsAndReturnsOriginal(BevelMinifyFormat format, string code, string bad)
    {
        var r = Create().Minify(bad, format, "broken");
        if (r.Minified)
        {
            // NUglify recovered; the contract (no throw, non-empty output) still holds.
            Assert.False(string.IsNullOrWhiteSpace(r.Code));
            return;
        }

        Assert.Equal(bad, r.Code);
        var warning = Assert.Single(_logs.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(code, warning.Message);
        Assert.Contains("broken", warning.Message);
        Assert.Contains("/diagnostics/" + code.ToLowerInvariant(), warning.Message);
    }

    [Fact]
    public void Js_SyntaxError_UnderWarn_ReturnsOriginal_NotMinified()
    {
        const string bad = "function ( { var = ; ((";
        var r = Create().Minify(bad, BevelMinifyFormat.JavaScript, "broken.js");
        Assert.False(r.Minified);
        Assert.Equal(bad, r.Code);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("BEVEL144"));
    }

    [Fact]
    public void Js_SyntaxError_UnderFail_ThrowsWithCodeAndHelpUrl()
    {
        var ex = Assert.Throws<BevelMinifyException>(() =>
            Create(o => o.OnError = BevelMinifyErrorPolicy.Fail)
                .Minify("function ( { var = ; ((", BevelMinifyFormat.JavaScript, "broken.js"));
        Assert.Equal("BEVEL144", ex.Code);
        Assert.Contains("BEVEL144", ex.Message);
        Assert.Contains("broken.js", ex.Message);
        Assert.Contains("/diagnostics/bevel144", ex.Message);
    }

    [Fact]
    public void Css_SyntaxError_UnderFail_ThrowsBevel143_OrMinifiesIfRecovered()
    {
        var minifier = Create(o => o.OnError = BevelMinifyErrorPolicy.Fail);
        try
        {
            var r = minifier.Minify("a { color: red; } } } @media {{{ ;;; ", BevelMinifyFormat.Css, "broken.css");
            Assert.True(r.Minified);
        }
        catch (BevelMinifyException ex)
        {
            Assert.Equal("BEVEL143", ex.Code);
            Assert.Contains("/diagnostics/bevel143", ex.Message);
        }
    }

    [Fact]
    public void Html_FailureCodeIsBevel145()
    {
        // A configure callback that throws exercises the engine's catch-all path deterministically.
        var minifier = Create(o =>
        {
            o.OnError = BevelMinifyErrorPolicy.Fail;
            o.ConfigureHtml = _ => throw new InvalidOperationException("settings exploded");
        });
        var ex = Assert.Throws<BevelMinifyException>(() =>
            minifier.Minify("<p>x</p>", BevelMinifyFormat.Html, "p.html"));
        Assert.Equal("BEVEL145", ex.Code);
        Assert.Contains("settings exploded", ex.Message);
        Assert.Contains("/diagnostics/bevel145", ex.Message);
    }

    [Fact]
    public void Html_FailureUnderWarn_LogsBevel145_AndReturnsOriginal()
    {
        var minifier = Create(o => o.ConfigureHtml = _ => throw new InvalidOperationException("settings exploded"));
        var r = minifier.Minify("<p>   x</p>", BevelMinifyFormat.Html, "p.html");
        Assert.False(r.Minified);
        Assert.Equal("<p>   x</p>", r.Code);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("BEVEL145"));
    }

    // ---- guard rails ----

    [Fact]
    public void OversizedInput_PassesThroughUnchanged()
    {
        var input = SiteTestBase.Samples.Css;
        var r = Create(o => o.MaxInputBytes = 16).Minify(input, BevelMinifyFormat.Css, "big.css");
        Assert.False(r.Minified);
        Assert.Equal(input, r.Code);
        Assert.DoesNotContain(_logs.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public void InputAtLimit_IsStillMinified()
    {
        var input = "a { color : red }";
        var r = Create(o => o.MaxInputBytes = System.Text.Encoding.UTF8.GetByteCount(input))
            .Minify(input, BevelMinifyFormat.Css, "edge.css");
        Assert.True(r.Minified);
    }

    // ---- concurrency ----

    [Fact]
    public async Task ParallelMinification_WithDistinctOverrides_IsDeterministic()
    {
        var minifier = Create();
        const string html = "<body>\n  <p>   hi   </p>\n</body>";
        const string js = "function  f ( a )  { return   a + 1 ; }\nf( 2 );";

        var jobs = Enumerable.Range(0, 64).Select(i => Task.Run(() =>
        {
            switch (i % 3)
            {
                case 0:
                {
                    // Each call toggles a different HTML setting; results must never bleed between calls.
                    var keep = i % 2 == 0;
                    var r = minifier.Minify(html, BevelMinifyFormat.Html, "h" + i,
                        s => s.RemoveComments = keep, null, null);
                    return (i, kind: 0, keep, r.Code);
                }
                case 1:
                {
                    var upper = i % 2 == 0;
                    var r = minifier.Minify("a{color:#ABCDEF}", BevelMinifyFormat.Css, "c" + i, null,
                        s => s.ColorNames = upper ? CssColor.Hex : CssColor.Strict, null);
                    return (i, kind: 1, upper, r.Code);
                }
                default:
                {
                    var mangle = i % 2 == 0;
                    var r = minifier.Minify(js, BevelMinifyFormat.JavaScript, "j" + i, null, null,
                        s => s.LocalRenaming = mangle ? LocalRenaming.CrunchAll : LocalRenaming.KeepAll);
                    return (i, kind: 2, mangle, r.Code);
                }
            }
        })).ToList();
        var results = await Task.WhenAll(jobs);

        var htmlOut = results.Where(r => r.kind == 0).Select(r => r.Code).Distinct().ToList();
        Assert.Single(htmlOut);
        Assert.Contains("</body>", htmlOut[0]);
        Assert.Single(results.Where(r => r.kind == 1).Select(r => r.Code).Distinct());
        var jsGroups = results.Where(r => r.kind == 2).GroupBy(r => r.Item3).ToList();
        foreach (var g in jsGroups) Assert.Single(g.Select(r => r.Code).Distinct());
        // Renaming on vs off must produce different, valid output.
        var on = jsGroups.Single(g => g.Key).First().Code;
        var off = jsGroups.Single(g => !g.Key).First().Code;
        Assert.Contains("function f(a)", off);
        Assert.NotEqual(on, off);
        Assert.DoesNotContain(_logs.Entries, e => e.Level >= LogLevel.Warning);
    }

    // ---- JSON script preservation ----

    [Fact]
    public void Html_PreservesJsonLdEscapesVerbatim_WhileMinifyingSurroundingHtmlAndJs()
    {
        const string jsonLd =
            """<script type="application/ld+json" data-bevel-structured-data>{"@context":"https://schema.org","description":"GitMetadata\u003CT\u003E \u0026 \u003C/script\u003E"}</script>""";
        var html = $$"""
            <!doctype html>
            <html>
              <head>
                <!-- remove me -->
                <script>
                  var x = 1;
                  console.log( x + 2 );
                </script>
                {{jsonLd}}
              </head>
              <body>  <p>  Hello   world  </p>  </body>
            </html>
            """;

        var r = Create().Minify(html, BevelMinifyFormat.Html, "diag.html");

        Assert.True(r.Minified);
        Assert.Contains(jsonLd, r.Code);
        Assert.DoesNotContain("GitMetadata<T>", r.Code);
        Assert.DoesNotContain("remove me", r.Code);
        Assert.Contains("console.log(x+2)", r.Code);
        Assert.Contains("<p>Hello world</p>", r.Code);
        Assert.DoesNotContain(_logs.Entries, e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public void Html_PreservesMultipleJsonScriptsInHeadAndBody()
    {
        const string ldJson = """<script type="application/ld+json">{"name":"A\u003CB\u003E"}</script>""";
        const string appJson = """<script type="application/json; charset=utf-8" id="state">{"html":"\u003Cdiv\u003E\u003C/div\u003E"}</script>""";
        const string customJson = """<script type="application/vnd.test+json">{"amp":"x\u0026y"}</script>""";
        var html = $$"""
            <html>
              <head>
                {{ldJson}}
                <script>const s = '<script type="application/json">ignored<\/script>'; console.log(s);</script>
              </head>
              <body>
                {{appJson}}
                {{customJson}}
              </body>
            </html>
            """;

        var r = Create().Minify(html, BevelMinifyFormat.Html, "multi.html");

        Assert.True(r.Minified);
        Assert.Contains(ldJson, r.Code);
        Assert.Contains(appJson, r.Code);
        Assert.Contains(customJson, r.Code);
        Assert.DoesNotContain("bevel-json-", r.Code);
        Assert.True(r.Code.IndexOf(ldJson, StringComparison.Ordinal) < r.Code.IndexOf(appJson, StringComparison.Ordinal));
        Assert.True(r.Code.IndexOf(appJson, StringComparison.Ordinal) < r.Code.IndexOf(customJson, StringComparison.Ordinal));
    }
}
