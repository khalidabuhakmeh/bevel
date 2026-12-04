namespace Bevel;

/// <summary>Messages for the dev tools diagnostics (BEVEL127 to BEVEL129). Each ends with its help link.</summary>
internal static class DevToolsDiagnostics
{
    public const string Available = "BEVEL127";
    public const string RemoteAllowed = "BEVEL128";
    public const string PanelFailed = "BEVEL129";

    public static string AvailableMessage(string url)
    {
        return DiagnosticLinks.Append($"{Available}: Bevel dev tools are available at {url}", Available);
    }

    public static string RemoteAllowedMessage()
    {
        return DiagnosticLinks.Append(
            $"{RemoteAllowed}: BevelOptions.DevTools.AllowRemote is enabled. Anyone who can reach this server and sends an allowed Host header can read dev tools data. Use it only on a trusted network.",
            RemoteAllowed);
    }

    public static string PanelFailedMessage(string panelId, string reason)
    {
        return DiagnosticLinks.Append($"{PanelFailed}: Dev tools panel '{panelId}' failed ({reason}).", PanelFailed);
    }

    /// <summary>The generic text shown in place of a failed panel; it never contains exception text.</summary>
    public const string PanelFailedSummary = "Panel failed (BEVEL129)";
}
