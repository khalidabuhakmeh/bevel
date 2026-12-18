namespace Bevel.Editor.Internal;

/// <summary>Registers the <c>Edit</c> toggle button in the Bevel dev tools bar.</summary>
internal sealed class EditorDevToolsAction : IBevelDevToolsAction
{
    public const string ActionId = "editor.toggle";

    public string Id => ActionId;
    public string Title => "Edit";
    public int Order => 10;
    public string Icon => "edit";
    public DevToolsActionKind Kind => DevToolsActionKind.Toggle;
    public string Hint => "Alt+Shift+E";
}
