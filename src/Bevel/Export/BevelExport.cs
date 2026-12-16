using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel;

/// <summary>Helpers for code that runs both live and during a static export.</summary>
public static class BevelExport
{
    /// <summary>True when <paramref name="context" /> is a static-export render, false for a live request.</summary>
    /// <param name="context">The current HTTP context.</param>
    public static bool IsExporting(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.RequestServices?.GetService<BevelExportState>()?.Active == true;
    }
}
