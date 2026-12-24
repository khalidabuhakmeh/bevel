using System.ComponentModel;

namespace Bevel;

/// <summary>
///     Implemented by prebuild-generated site data classes so Development live reload can atomically swap in fresh
///     in-memory JSON snapshots without restarting the host process. Public only because generated code is compiled
///     into the user's assembly, which cannot see internal types of Bevel.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IBevelReloadableData
{
    /// <summary>Sanitized root namespace matching embedded resource naming (<c>Bevel.Data.&lt;ns&gt;.&lt;dataset&gt;.&lt;hash&gt;.json</c>).</summary>
    string RootNamespace { get; }

    /// <summary>Monotonically increasing snapshot generation (0 for the initial embedded resources).</summary>
    long Generation { get; }

    /// <summary>Atomically swaps every dataset snapshot in memory. Existing readers finish on their previous snapshot.</summary>
    void ApplySnapshots(IReadOnlyDictionary<string, byte[]> snapshots);
}

/// <summary>
///     Notifies runtime services when Bevel reloads prebuild datasets in Development without restarting the process.
///     Services that cache data derived from <c>ISiteData</c> (such as lookup indexes) can compare
///     <see cref="Generation" /> or subscribe to <see cref="Reloaded" /> to invalidate their caches.
/// </summary>
public interface IBevelDataChangeNotifier
{
    /// <summary>Monotonically increasing count of live reloads since startup (0 before the first reload).</summary>
    long Generation { get; }

    /// <summary>Raised after fresh snapshots have been atomically applied to the generated site data singleton.</summary>
    event Action? Reloaded;
}

internal sealed class BevelDataChangeNotifier : IBevelDataChangeNotifier
{
    private long _generation;

    public long Generation => Volatile.Read(ref _generation);

    public event Action? Reloaded;

    internal long Notify()
    {
        var next = Interlocked.Increment(ref _generation);
        if (Reloaded is not { } handlers) return next;
        foreach (var handler in handlers.GetInvocationList())
        {
            try
            {
                ((Action)handler)();
            }
            catch
            {
                // Keep notifying remaining subscribers even if one observer fails.
            }
        }

        return next;
    }
}
