using System.Text;
using System.Text.RegularExpressions;
using Meziantou.Framework.WebPlatform.Css.Om;
using Meziantou.Framework.WebPlatform.Dom;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     BEVEL108: after the engine parsed the document, compares the number of top-level rules in each
///     <c>&lt;style data-card&gt;</c> with the rules the engine kept. Only whole rules are compared; individual declarations
///     are never inspected (the engine serializes some, such as vendor-prefixed ones, differently while still applying them).
///     Never throws: detection is best effort and must not fail a render.
/// </summary>
internal static partial class CssDropDetector
{
    public static IReadOnlyList<string> Detect(Document document)
    {
        var found = new List<string>();
        try
        {
            foreach (var sheet in document.StyleSheets)
            {
                if (sheet is not CssStyleSheet css || sheet.OwnerNode is not Element owner) continue;
                var label = owner.GetAttribute("data-card");
                if (label is null) continue;
                var expected = TopLevelRules(CommentRegex().Replace(owner.TextContent ?? "", ""));
                if (expected == 0) continue;
                var kept = (int)css.CssRules.Length;
                if (kept == 0)
                    found.Add($"stylesheet '{label}' was ignored entirely (the engine parsed none of its {expected} rule(s))");
                else if (kept < expected)
                    found.Add($"stylesheet '{label}': the engine dropped {expected - kept} of {expected} rule(s) (unsupported or invalid CSS)");
            }
        }
        catch (Exception)
        {
            // best effort
        }

        return found;
    }

    /// <summary>Counts top-level rules: every <c>{...}</c> block at depth 0 (statement at-rules such as <c>@import</c> have none).</summary>
    private static int TopLevelRules(string css)
    {
        int depth = 0, count = 0;
        char quote = '\0';
        foreach (var c in css)
        {
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            switch (c)
            {
                case '"' or '\'': quote = c; break;
                case '{': depth++; break;
                case '}' when depth > 0:
                    if (--depth == 0) count++;
                    break;
            }
        }

        return count;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CommentRegex();
}
