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
        List<string>? protectedJsonScripts = null;
        string? jsonToken = null;
        var original = input;
        if (format == BevelMinifyFormat.Html)
        {
            input = ProtectJsonScripts(input, out protectedJsonScripts, out jsonToken);
            if (input.Contains('@') && !input.Contains(AtPlaceholder, StringComparison.Ordinal))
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
        if (protectedJsonScripts is { Count: > 0 } && jsonToken is not null)
            code = RestoreJsonScripts(code, protectedJsonScripts, jsonToken);
        return new BevelMinifyResult(code, true, warnings);
    }

    private static string ProtectJsonScripts(string input, out List<string>? saved, out string? token)
    {
        saved = null;
        token = null;
        if (!input.Contains("<script", StringComparison.OrdinalIgnoreCase) ||
            !input.Contains("json", StringComparison.OrdinalIgnoreCase))
            return input;

        StringBuilder? sb = null;
        var copied = 0;
        var pos = 0;
        while (pos < input.Length)
        {
            var open = input.IndexOf("<script", pos, StringComparison.OrdinalIgnoreCase);
            if (open < 0) break;

            var afterName = open + 7;
            if (afterName >= input.Length) break;
            var next = input[afterName];
            if (!(char.IsWhiteSpace(next) || next is '>' or '/'))
            {
                pos = afterName;
                continue;
            }

            if (!TryParseScriptTag(input, afterName, out var tagEnd, out var type))
                break;

            var bodyStart = tagEnd + 1;
            var closeStart = input.IndexOf("</script", bodyStart, StringComparison.OrdinalIgnoreCase);
            if (closeStart < 0) break;
            var closeEnd = input.IndexOf('>', closeStart + 8);
            if (closeEnd < 0) break;
            var scriptEnd = closeEnd + 1;

            if (IsJsonScriptType(type))
            {
                if (saved is null)
                {
                    saved = [];
                    token = input.Contains("bevel-json-", StringComparison.Ordinal)
                        ? $"bevel-json-{Guid.NewGuid():N}-"
                        : "bevel-json-";
                    sb = new StringBuilder(input.Length);
                }

                sb!.Append(input, copied, open - copied);
                sb.Append("<!--#").Append(token).Append(saved.Count).Append("-->");
                saved.Add(input.Substring(open, scriptEnd - open));
                copied = scriptEnd;
            }

            pos = scriptEnd;
        }

        if (saved is null) return input;
        sb!.Append(input, copied, input.Length - copied);
        return sb.ToString();
    }

    private static string RestoreJsonScripts(string code, List<string> saved, string token)
    {
        var sb = new StringBuilder(code.Length);
        var pos = 0;
        for (var i = 0; i < saved.Count; i++)
        {
            var marker = $"<!--#{token}{i}-->";
            var idx = code.IndexOf(marker, pos, StringComparison.Ordinal);
            if (idx < 0)
            {
                idx = code.IndexOf(marker, StringComparison.Ordinal);
                if (idx < 0) continue;
            }

            sb.Append(code, pos, idx - pos);
            sb.Append(saved[i]);
            pos = idx + marker.Length;
        }

        sb.Append(code, pos, code.Length - pos);
        return sb.ToString();
    }

    private static bool TryParseScriptTag(string input, int p, out int tagEnd, out string? type)
    {
        tagEnd = -1;
        type = null;
        while (p < input.Length)
        {
            while (p < input.Length && (char.IsWhiteSpace(input[p]) || input[p] == '/')) p++;
            if (p >= input.Length) return false;
            if (input[p] == '>')
            {
                tagEnd = p;
                return true;
            }

            var nameStart = p;
            while (p < input.Length && !char.IsWhiteSpace(input[p]) && input[p] is not ('=' or '>' or '/')) p++;
            if (p == nameStart) p++;
            var attrName = input.AsSpan(nameStart, p - nameStart);

            while (p < input.Length && char.IsWhiteSpace(input[p])) p++;
            string? value = null;
            if (p < input.Length && input[p] == '=')
            {
                p++;
                while (p < input.Length && char.IsWhiteSpace(input[p])) p++;
                if (p >= input.Length) return false;
                if (input[p] is '"' or '\'')
                {
                    var quote = input[p++];
                    var valStart = p;
                    while (p < input.Length && input[p] != quote) p++;
                    if (p >= input.Length) return false;
                    value = input.Substring(valStart, p - valStart);
                    p++;
                }
                else
                {
                    var valStart = p;
                    while (p < input.Length && !char.IsWhiteSpace(input[p]) && input[p] != '>') p++;
                    value = input.Substring(valStart, p - valStart);
                }
            }

            if (type is null && value is not null && attrName.Equals("type", StringComparison.OrdinalIgnoreCase))
                type = value;
        }

        return false;
    }

    private static bool IsJsonScriptType(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return false;
        var span = type.AsSpan().Trim();
        var semi = span.IndexOf(';');
        if (semi >= 0) span = span[..semi].Trim();
        return span.Equals("application/ld+json", StringComparison.OrdinalIgnoreCase)
               || span.Equals("application/json", StringComparison.OrdinalIgnoreCase)
               || span.EndsWith("+json", StringComparison.OrdinalIgnoreCase);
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
