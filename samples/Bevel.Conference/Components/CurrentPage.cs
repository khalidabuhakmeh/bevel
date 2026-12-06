namespace Bevel.Conference.Components;

/// <summary>
/// Which nav item is the current page. A page sets it, and the layout re-renders to show it.
/// Scoped, so every request and every exported page gets its own.
/// </summary>
public sealed class CurrentPage
{
    public string? Key { get; private set; }
    public event Action? Changed;

    public void Set(string key)
    {
        Key = key;
        Changed?.Invoke();
    }
}
