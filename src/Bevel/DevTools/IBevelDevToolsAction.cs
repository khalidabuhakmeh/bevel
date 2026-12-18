namespace Bevel;

/// <summary>Interaction style of an <see cref="IBevelDevToolsAction" /> button in the in-page toolbar.</summary>
public enum DevToolsActionKind
{
    /// <summary>Pressing the button toggles an on/off mode (<c>aria-pressed</c>).</summary>
    Toggle = 0,

    /// <summary>Pressing the button fires a one-shot event.</summary>
    Trigger = 1
}

/// <summary>
///     Adds an interactive button to the in-page Bevel dev tools toolbar (Development only). Clicking the button
///     dispatches a <c>bevel:devtools:action</c> event on <c>window</c> so an add-on script (such as <c>Bevel.Editor</c>)
///     can react while keeping the toolbar's closed Shadow DOM isolated and Bevel core read-only. Register with
///     <see cref="DevToolsServiceCollectionExtensions.AddBevelDevToolsAction{TAction}" />.
/// </summary>
public interface IBevelDevToolsAction
{
    /// <summary>Stable, namespaced id validated by <see cref="DevToolsPanelId.IsValid" /> (for example <c>editor.toggle</c>).</summary>
    string Id { get; }

    /// <summary>Short button label shown on the toolbar.</summary>
    string Title { get; }

    /// <summary>Sort order, ascending; ties are broken by <see cref="Id" />.</summary>
    int Order { get; }

    /// <summary>Allowlisted icon name (<c>edit</c>, <c>data</c>, <c>routes</c>, <c>search</c>, <c>card</c>, <c>build</c>).</summary>
    string Icon => "edit";

    /// <summary>Whether the button acts as a toggle or a one-shot trigger.</summary>
    DevToolsActionKind Kind => DevToolsActionKind.Toggle;

    /// <summary>Optional tooltip / shortcut hint (for example <c>Alt+Shift+E</c>).</summary>
    string? Hint => null;
}
