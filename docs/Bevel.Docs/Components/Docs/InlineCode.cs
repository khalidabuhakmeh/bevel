using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace Bevel.Docs.Components.Docs;

/// <summary>Renders table-cell text that uses only <c>`code`</c> spans: everything is HTML-encoded, backticks become &lt;code&gt;.</summary>
internal static partial class InlineCode
{
    [GeneratedRegex("`([^`]+)`")]
    private static partial Regex Span();

    public static MarkupString Render(string? text)
        => new(Span().Replace(WebUtility.HtmlEncode(text ?? ""), static m => $"<code>{m.Groups[1].Value}</code>"));
}
