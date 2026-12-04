using System.Text;

namespace Bevel.BuildTasks;

/// <summary>
///     Windows command-line quoting for runtimes where <c>ProcessStartInfo.ArgumentList</c> does not exist (.NET Framework).
///     The result round-trips through the standard <c>CommandLineToArgvW</c> / C runtime parsing rules.
///     No shell is involved either way, so there is nothing else to escape (cmd.exe is never used).
/// </summary>
internal static class CommandLineQuoting
{
    public static string Join(IEnumerable<string> arguments)
    {
        var sb = new StringBuilder();
        foreach (var a in arguments)
        {
            if (sb.Length > 0) sb.Append(' ');
            AppendQuoted(sb, a);
        }

        return sb.ToString();
    }

    public static string Quote(string argument)
    {
        var sb = new StringBuilder();
        AppendQuoted(sb, argument);
        return sb.ToString();
    }

    private static void AppendQuoted(StringBuilder sb, string arg)
    {
        if (arg.Length > 0 && arg.IndexOfAny([' ', '\t', '\n', '\v', '"']) < 0)
        {
            sb.Append(arg);
            return;
        }

        sb.Append('"');
        for (var i = 0; i < arg.Length; i++)
        {
            var backslashes = 0;
            while (i < arg.Length && arg[i] == '\\')
            {
                backslashes++;
                i++;
            }

            if (i == arg.Length)
            {
                // Trailing backslashes precede the closing quote: double them.
                sb.Append('\\', backslashes * 2);
                break;
            }

            if (arg[i] == '"')
            {
                // Backslashes before a quote: double them, then escape the quote.
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
            }
            else
            {
                sb.Append('\\', backslashes);
                sb.Append(arg[i]);
            }
        }

        sb.Append('"');
    }
}
