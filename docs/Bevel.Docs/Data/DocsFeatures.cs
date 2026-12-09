namespace Bevel.Docs.Data;

/// <summary>
///     Site-wide render switches. Flip a default here, in one place, to change the whole site.
/// </summary>
public static class DocsFeatures
{
    private static readonly AsyncLocal<bool?> SinceOverride = new();

    /// <summary>
    ///     The default for <see cref="ShowSinceBadges" />. Set to <c>true</c> at 1.0, when "since" badges become
    ///     useful again. The <c>since</c> metadata stays in the data either way.
    /// </summary>
    public const bool ShowSinceBadgesDefault = false;

    /// <summary>
    ///     Whether any "Since" badge renders: the page badge, the diagnostics badge, the inline
    ///     <c>:since[x]</c> marker and the <c>&lt;Since /&gt;</c> component.
    /// </summary>
    public static bool ShowSinceBadges => SinceOverride.Value ?? ShowSinceBadgesDefault;

    /// <summary>Overrides <see cref="ShowSinceBadges" /> for the current async flow (tests). Dispose to restore.</summary>
    public static IDisposable OverrideShowSinceBadges(bool value)
    {
        var previous = SinceOverride.Value;
        SinceOverride.Value = value;
        return new Restore(() => SinceOverride.Value = previous);
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
