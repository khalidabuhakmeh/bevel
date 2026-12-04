using Microsoft.Extensions.Logging;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     Per-render state for writing nodes: site links, export mode, and the diagnostics sink. In export mode an error throws
///     <see cref="BevelStructuredDataException"/>; live, it is logged and recorded. Messages must only contain
///     <see cref="DiagnosticText.Safe"/> values, never content values.
/// </summary>
internal sealed class NodeWriteContext(ISiteLinks links, bool exportMode, ILogger? logger = null)
{
    public ISiteLinks Links { get; } = links;
    public bool ExportMode { get; } = exportMode;
    public List<StructuredDataIssue> Diagnostics { get; } = [];

    public void Error(string code, string message)
    {
        if (ExportMode) throw new BevelStructuredDataException(code, message);
        Add(true, code, message);
    }

    /// <summary>Records a prepared issue (message already safe); throws for errors in export mode.</summary>
    public void Report(StructuredDataIssue issue)
    {
        if (issue.IsError && ExportMode) throw new BevelStructuredDataException(issue.Code, issue.Message);
        Diagnostics.Add(issue);
        logger?.Log(issue.IsError ? LogLevel.Error : LogLevel.Warning, Internal.Diagnostics.EventFor(issue.Code), "{Diagnostic}",
            Internal.Diagnostics.FormatAs(issue.IsError ? "error" : "warning", issue.Code, issue.Message));
    }

    public void Warn(string code, string message) => Add(false, code, message);

    private void Add(bool isError, string code, string message)
    {
        Diagnostics.Add(new StructuredDataIssue(code, isError ? IssueSeverity.Error : IssueSeverity.Warning, message));
        logger?.Log(isError ? LogLevel.Error : LogLevel.Warning, Internal.Diagnostics.EventFor(code), "{Diagnostic}",
            Internal.Diagnostics.FormatAs(isError ? "error" : "warning", code, message));
    }
}
