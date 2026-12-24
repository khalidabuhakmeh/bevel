using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace Bevel;

/// <summary>Diagnostic error broadcast to connected dev browsers without crashing the server.</summary>
internal sealed record DevLiveError(string Code, string Message, string? File = null, int? Line = null);

/// <summary>
///     Development-only SSE broadcast hub for <c>/_bevel/live</c>. Manages up to 32 concurrent browser connections
///     with bounded drop-oldest channels so slow tabs never block reloads or leak memory.
/// </summary>
internal sealed class DevLiveReloadHub
{
    internal const int MaxSubscribers = 32;
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);
    private static readonly object ActiveLock = new();
    private static readonly List<WeakReference<DevLiveReloadHub>> ActiveHubs = [];

    private readonly ConcurrentDictionary<Guid, Channel<string>> _subscribers = new();
    private DevLiveError? _lastError;

    public DevLiveReloadHub()
    {
        lock (ActiveLock)
            ActiveHubs.Add(new WeakReference<DevLiveReloadHub>(this));
    }

    /// <summary>Broadcasts a .NET Hot Reload refresh event to every live Development SSE hub in this process.</summary>
    internal static void BroadcastHotReload()
    {
        List<DevLiveReloadHub> targets = [];
        lock (ActiveLock)
        {
            for (var i = ActiveHubs.Count - 1; i >= 0; i--)
            {
                if (ActiveHubs[i].TryGetTarget(out var hub))
                    targets.Add(hub);
                else
                    ActiveHubs.RemoveAt(i);
            }
        }

        foreach (var hub in targets)
            hub.PublishReload("hot-reload", 0, 0);
    }

    public DevLiveError? LastError => Volatile.Read(ref _lastError);

    public int SubscriberCount => _subscribers.Count;

    public (Guid Id, ChannelReader<string> Reader)? TrySubscribe()
    {
        if (_subscribers.Count >= MaxSubscribers) return null;
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(16)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });
        if (!_subscribers.TryAdd(id, channel)) return null;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        if (_subscribers.TryRemove(id, out var ch))
            ch.Writer.TryComplete();
    }

    public void PublishCss(IReadOnlyList<string> urls) =>
        Broadcast(new { type = "css", urls, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });

    public void PublishAsset(IReadOnlyList<string> urls) =>
        Broadcast(new { type = "asset", urls, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });

    public void PublishReload(string reason, long durationMs, long generation) =>
        Broadcast(new { type = "reload", reason, durationMs, generation, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });

    public void PublishError(DevLiveError error)
    {
        Volatile.Write(ref _lastError, error);
        Broadcast(new { type = "error", error.Code, error.Message, error.File, error.Line });
    }

    public void ClearError()
    {
        if (Interlocked.Exchange(ref _lastError, null) is not null)
            Broadcast(new { type = "clear-error" });
    }

    private void Broadcast(object payload)
    {
        if (_subscribers.IsEmpty) return;
        var json = JsonSerializer.Serialize(payload, JsonOpts);
        var frame = $"data: {json}\n\n";
        foreach (var (_, ch) in _subscribers)
            ch.Writer.TryWrite(frame);
    }
}
