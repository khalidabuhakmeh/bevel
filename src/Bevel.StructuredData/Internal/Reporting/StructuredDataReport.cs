namespace Bevel.StructuredData.Internal;

/// <summary>Thread-safe store of findings per route. A route's entry is replaced (never appended to) on every final render.</summary>
internal sealed class StructuredDataReport : IStructuredDataReport
{
    internal const int MaxRoutes = 10_000;
    internal const int MaxIssuesPerRoute = 500;

    private readonly object _gate = new();
    private readonly Dictionary<string, StructuredDataReportIssue[]> _pages = new(StringComparer.Ordinal);

    /// <summary>Replaces the issues for <paramref name="route"/> (empty removes it). Returns <c>true</c> if anything changed.</summary>
    public bool Replace(string route, IEnumerable<StructuredDataIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<StructuredDataReportIssue>();
        foreach (var i in issues)
        {
            var r = ToReport(i);
            var key = string.Join('\u0001', r.Code, r.Severity, r.NodeId, r.NodeType, r.Property, r.Property is null ? r.Message : "");
            if (!seen.Add(key)) continue;
            list.Add(r);
            if (list.Count >= MaxIssuesPerRoute) break;
        }

        lock (_gate)
        {
            var had = _pages.TryGetValue(route, out var old);
            if (list.Count == 0) return had && _pages.Remove(route);
            if (!had && _pages.Count >= MaxRoutes) return false;
            if (had && old!.AsSpan().SequenceEqual(list.ToArray())) return false;
            _pages[route] = list.ToArray();
            return true;
        }
    }

    public void Clear() { lock (_gate) _pages.Clear(); }

    public StructuredDataReportSnapshot GetSnapshot()
    {
        lock (_gate)
        {
            var pages = _pages.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new StructuredDataReportPage(p.Key, Array.AsReadOnly((StructuredDataReportIssue[])p.Value.Clone()))).ToList();
            return new StructuredDataReportSnapshot(DateTimeOffset.UtcNow, GoogleGuidance.CheckedOn, Array.AsReadOnly(pages.ToArray()));
        }
    }

    private static StructuredDataReportIssue ToReport(StructuredDataIssue i) =>
        new(i.Code, i.IsError ? "error" : "warning", i.NodeId, i.NodeType, i.Property, i.Message, i.DocUrl ?? Diagnostics.HelpUrl(i.Code));
}
