using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Internal;

/// <summary>Decides whether JSON-LD can be emitted: it needs <c>BevelOptions.SiteUrl</c> to build absolute <c>@id</c>s.</summary>
internal interface ISiteUrlGuard
{
    /// <summary>
    ///     <c>true</c> when <c>SiteUrl</c> is set. When it is not: throws BEVEL118 in export mode; otherwise logs BEVEL118 once per
    ///     process as a warning and returns <c>false</c>.
    /// </summary>
    bool CanEmit { get; }
}

internal sealed class SiteUrlGuard(IOptions<BevelOptions> options, IExportModeDetector export, ILogger<SiteUrlGuard> logger) : ISiteUrlGuard
{
    private int _warned;

    public bool CanEmit
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(options.Value.SiteUrl)) return true;
            const string message = "Structured data needs BevelOptions.SiteUrl to build absolute @id and url values; set it (for example \"https://example.com\").";
            if (export.IsExportMode)
                throw new BevelStructuredDataException(Diagnostics.SiteUrlMissing, message);
            if (Interlocked.Exchange(ref _warned, 1) == 0)
                logger.Log(LogLevel.Warning, Diagnostics.EventFor(Diagnostics.SiteUrlMissing),
                    Diagnostics.FormatAs("warning", Diagnostics.SiteUrlMissing, message + " No JSON-LD will be emitted."));
            return false;
        }
    }
}
