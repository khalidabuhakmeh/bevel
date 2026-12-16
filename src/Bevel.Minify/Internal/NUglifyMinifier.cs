using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUglify;
using NUglify.Css;
using NUglify.Html;
using NUglify.JavaScript;

namespace Bevel.Minify.Internal;

/// <summary>
///     <see cref="IBevelMinifier" /> over NUglify. NUglify settings objects are mutable and not thread-safe, so every
///     call builds fresh <see cref="HtmlSettings" />, <see cref="CssSettings" /> and <see cref="CodeSettings" />.
/// </summary>
internal sealed class NUglifyMinifier(IOptions<BevelMinifyOptions> options, ILogger<NUglifyMinifier> logger)
    : IBevelMinifier
{
    private const string AtPlaceholder = "bevel-at--";

    // An attribute name starting with '@' inside a start tag: preceded by whitespace, followed by a name and '=' / space / '>' / '/'.
    private static readonly Regex AtAttribute = new(@"(?<=<[a-zA-Z][^<>]*?\s)@(?=[\w:.\-\[\]]+\s*(?:=|\s|/?>))",
        RegexOptions.CultureInvariant | RegexOptions.Compiled, TimeSpan.FromSeconds(2));

    private readonly BevelMinifyOptions _options = options.Value;

    public BevelMinifyResult Minify(string input, BevelMinifyFormat format, string? sourceName = null) =>
        Minify(input, format, sourceName, null, null, null);

    public BevelMinifyResult Minify(string input, BevelMinifyFormat format, string? sourceName,
        Action<HtmlSettings>? overrideHtml, Action<CssSettings>? overrideCss, Action<CodeSettings>? overrideJavaScript)
    {
        ArgumentNullException.ThrowIfNull(input);
        var name = string.IsNullOrEmpty(sourceName) ? "(unnamed)" : sourceName;

        if (string.IsNullOrWhiteSpace(input)) return new BevelMinifyResult(input, false, []);

        if (Encoding.UTF8.GetByteCount(input) > _options.MaxInputBytes)
        {
            logger.LogDebug("Bevel.Minify: '{Source}' exceeds MaxInputBytes ({Max}); passing through unchanged.", name,
                _options.MaxInputBytes);
            return new BevelMinifyResult(input, false, []);
        }

        // NUglify's HTML parser rejects attribute names that start with '@' (Alpine/Vue "@click"). Swap them for a
        // placeholder prefix before parsing and restore afterwards so such pages minify instead of falling back.
        var protectedAt = false;
        var original = input;
        if (format == BevelMinifyFormat.Html && input.Contains('@') && !input.Contains(AtPlaceholder, StringComparison.Ordinal))
        {
            try
            {
                var swapped = AtAttribute.Replace(input, AtPlaceholder);
                protectedAt = swapped != input;
                input = swapped;
            }
            catch (RegexMatchTimeoutException)
            {
                // Leave the input as-is; the parser then reports the '@' and the error policy applies.
            }
        }

        UglifyResult result;
        try
        {
            result = format switch
            {
                BevelMinifyFormat.Css => Uglify.Css(input, name, CreateCss(overrideCss)),
                BevelMinifyFormat.JavaScript => Uglify.Js(input, name, CreateJs(overrideJavaScript)),
                _ => Uglify.Html(input, CreateHtml(overrideHtml, overrideCss, overrideJavaScript), name)
            };
        }
        catch (Exception ex) when (ex is not BevelMinifyException)
        {
            return Fail(original, format, name, [ex.GetType().Name + ": " + ex.Message]);
        }

        var errors = result.Errors.Where(static e => e.IsError).Select(static e => e.ToString() ?? e.Message).ToList();
        if (result.HasErrors && errors.Count == 0) errors.Add("NUglify reported an error.");
        if (errors.Count == 0 && string.IsNullOrWhiteSpace(result.Code))
            errors.Add("NUglify produced empty output for non-empty input.");
        if (errors.Count > 0) return Fail(original, format, name, errors);

        var warnings = result.Errors.Where(static e => !e.IsError).Select(static e => e.ToString() ?? e.Message)
            .ToList();
        var code = protectedAt ? result.Code.Replace(AtPlaceholder, "@", StringComparison.Ordinal) : result.Code;
        return new BevelMinifyResult(code, true, warnings);
    }

    private BevelMinifyResult Fail(string input, BevelMinifyFormat format, string name, List<string> errors)
    {
        var code = Diagnostics.CodeFor(format);
        var label = format switch
        {
            BevelMinifyFormat.Css => "CSS",
            BevelMinifyFormat.JavaScript => "JavaScript",
            _ => "HTML"
        };
        var detail = $"{label} minification failed for '{name}': {string.Join(" | ", errors.Take(3))}";
        if (_options.OnError == BevelMinifyErrorPolicy.Fail) throw new BevelMinifyException(code, detail);

        logger.LogWarning(new EventId(int.Parse(code.AsSpan(5)), code), "{Message}",
            Diagnostics.Format("warning", code, detail + " The original content is kept."));
        return new BevelMinifyResult(input, false, []);
    }

    private CssSettings CreateCss(Action<CssSettings>? overrides)
    {
        var s = new CssSettings { CommentMode = CssComment.Important, ColorNames = CssColor.Strict };
        _options.ConfigureCss?.Invoke(s);
        overrides?.Invoke(s);
        return s;
    }

    private CodeSettings CreateJs(Action<CodeSettings>? overrides)
    {
        var s = new CodeSettings { PreserveImportantComments = true, EvalTreatment = EvalTreatment.MakeImmediateSafe };
        _options.ConfigureJavaScript?.Invoke(s);
        overrides?.Invoke(s);
        return s;
    }

    private HtmlSettings CreateHtml(Action<HtmlSettings>? overrideHtml, Action<CssSettings>? overrideCss,
        Action<CodeSettings>? overrideJs)
    {
        var s = new HtmlSettings
        {
            RemoveOptionalTags = false, // keeps </body> for the DevTools toolbar
            RemoveAttributeQuotes = false,
            CollapseWhitespaces = true,
            KeepOneSpaceWhenCollapsing = true,
            DecodeEntityCharacters = false,
            RemoveJavaScript = false,
            RemoveComments = true,
            RemoveScriptStyleTypeAttribute = false, // keeps application/ld+json, text/template, module
            RemoveEmptyAttributes = false,
            RemoveInvalidClosingTags = false,
            MinifyCss = true,
            MinifyJs = true,
            CssSettings = CreateCss(overrideCss),
            JsSettings = CreateJs(overrideJs)
        };
        // Server-side includes (<!--#include ... -->). Conditional and knockout comments are kept by default.
        s.KeepCommentsRegex.Add(new Regex(@"^\s*#", RegexOptions.CultureInvariant));
        _options.ConfigureHtml?.Invoke(s);
        overrideHtml?.Invoke(s);
        return s;
    }
}
