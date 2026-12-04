using System.Globalization;
using System.Text;

namespace Bevel.Prebuild.BuildInfo;

/// <summary>
///     The only path from data into generated C# source. Always emits a regular <c>"…"</c> literal made of printable
///     ASCII and escapes; never verbatim, interpolated or raw literals, so no input can leave its literal.
/// </summary>
internal static class CSharpLiteral
{
    /// <summary>Returns <c>null</c> for null, otherwise an escaped regular string literal including the quotes.</summary>
    public static string Escape(string? value)
    {
        if (value is null) return "null";

        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (var c in value)
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\0': sb.Append("\\0"); break;
                case '\a': sb.Append("\\a"); break;
                case '\b': sb.Append("\\b"); break;
                case '\f': sb.Append("\\f"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '\v': sb.Append("\\v"); break;
                case >= ' ' and <= '~': sb.Append(c); break;
                // Everything else (C0/C1 controls, U+2028/2029/0085, non-ASCII, every UTF-16 surrogate individually,
                // which gives pair escapes for non-BMP and plain escapes for lone surrogates).
                default:
                    sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    break;
            }

        return sb.Append('"').ToString();
    }

    /// <summary>Truncates to at most <paramref name="max" /> UTF-16 units without splitting a surrogate pair.</summary>
    public static string? Truncate(string? value, int max)
    {
        if (value is null || value.Length <= max) return value;
        var end = max;
        if (end > 0 && char.IsHighSurrogate(value[end - 1]) && char.IsLowSurrogate(value[end])) end--;
        return value[..end];
    }
}
