using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     Development/live path: records each page's latest findings, logs one first-time notice, and keeps the report file
///     current with a debounced background write (never on the render path). Disposal flushes pending changes.
/// </summary>
internal sealed class LiveReportService : IDisposable
{
    private readonly StructuredDataReport _report;
    private readonly IOptions<BevelStructuredDataOptions> _options;
    private readonly ILogger<LiveReportService> _logger;
    private readonly string _contentRoot;
    private readonly TimeSpan _debounce;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private readonly object _flushGate = new();
    private bool _dirty, _scheduled, _disposed, _noticed, _writeFailed;

    /// <summary>Most routes whose "checked" state is remembered (oldest dropped first).</summary>
    internal const int MaxCheckedRoutes = 2048;

    private readonly bool _trackChecked;
    private readonly Dictionary<string, int> _checked = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<string> _checkedOrder = new();

    public LiveReportService(StructuredDataReport report, IOptions<BevelStructuredDataOptions> options,
        ILogger<LiveReportService> logger, IHostEnvironment? env = null, TimeSpan? debounce = null)
    {
        _report = report;
        _options = options;
        _logger = logger;
        _trackChecked = env?.IsDevelopment() == true; // Development only: Production keeps nothing extra
        _contentRoot = env?.ContentRootPath ?? Directory.GetCurrentDirectory();
        _debounce = debounce ?? TimeSpan.FromSeconds(1);
        _timer = new Timer(_ => OnTimer(), null, Timeout.Infinite, Timeout.Infinite);
    }

    /// <summary>Replaces <paramref name="route"/>'s findings with those of its latest render.</summary>
    public void Record(string route, IReadOnlyList<StructuredDataIssue> issues, int nodeCount = 0)
    {
        if (_trackChecked) MarkChecked(PanelKey(route), nodeCount);
        var changed = _report.Replace(route, issues);
        var dir = ReportFiles.ResolveDirectory(_contentRoot, _options.Value.ReportDirectory);
        if (dir is null) return;
        if (issues.Any(i => !i.IsError))
        {
            bool first;
            lock (_gate) { first = !_noticed; _noticed = true; }
            if (first)
                _logger.LogInformation(Diagnostics.EventFor(Diagnostics.MissingRecommended),
                    "Structured data has recommendations; see {Report}. Set Diagnostics=Detailed or Debug logging for per-issue output.",
                    ReportFiles.DisplayPath(_contentRoot, dir));
        }

        if (changed) MarkDirty();
    }

    /// <summary>Same shape the panel compares in (see <c>StructuredDataDevToolsPanel.NormalizeRoute</c>).</summary>
    private static string PanelKey(string route) => StructuredDataDevToolsPanel.NormalizeRoute(route);

    private void MarkChecked(string key, int nodeCount)
    {
        lock (_checked)
        {
            if (!_checked.ContainsKey(key))
            {
                _checkedOrder.Enqueue(key);
                while (_checkedOrder.Count > MaxCheckedRoutes) _checked.Remove(_checkedOrder.Dequeue());
            }

            _checked[key] = nodeCount;
        }
    }

    /// <summary>Whether <paramref name="route"/> rendered (even clean or empty) and how many nodes its latest render had.</summary>
    internal bool TryGetChecked(string route, out int nodeCount)
    {
        lock (_checked) return _checked.TryGetValue(PanelKey(route), out nodeCount);
    }

    internal int CheckedCount { get { lock (_checked) return _checked.Count; } }

    private void MarkDirty()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _dirty = true;
            if (_scheduled) return;
            _scheduled = true;
            _timer.Change(_debounce, Timeout.InfiniteTimeSpan);
        }
    }

    private void OnTimer()
    {
        lock (_gate) _scheduled = false;
        Flush();
    }

    private void Flush()
    {
        lock (_flushGate)
        {
            lock (_gate) { if (!_dirty) return; _dirty = false; }
            var dir = ReportFiles.ResolveDirectory(_contentRoot, _options.Value.ReportDirectory);
            if (dir is null) return;
            try
            {
                var skipped = ReportFiles.TryWrite(_report.GetSnapshot(), dir, _contentRoot);
                if (skipped is not null && !_writeFailed)
                {
                    _writeFailed = true;
                    _logger.LogWarning("Structured data report not written: {Reason}", skipped);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (!_writeFailed)
                {
                    _writeFailed = true;
                    _logger.LogWarning("Could not write the structured data report: {Reason}", e.GetType().Name);
                }
            }
        }
    }

    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; }
        _timer.Dispose();
        Flush();
    }
}
