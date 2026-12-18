namespace Bevel.Editor;

/// <summary>Built-in IDE URI presets for the "Open in IDE" button in the editor drawer.</summary>
public enum EditorIde
{
    /// <summary>Do not emit IDE deep links (default; keeps absolute file paths out of API payloads).</summary>
    None = 0,

    /// <summary>Visual Studio Code (<c>vscode://file/{fullPath}:{line}</c>).</summary>
    VsCode = 1,

    /// <summary>JetBrains Rider (<c>jetbrains://rider/navigate/reference?path={fullPath}&amp;line={line}</c>).</summary>
    Rider = 2,

    /// <summary>Cursor (<c>cursor://file/{fullPath}:{line}</c>).</summary>
    Cursor = 3,

    /// <summary>Zed (<c>zed://file/{fullPath}:{line}</c>).</summary>
    Zed = 4
}

/// <summary>
///     Options for the Development-only <c>Bevel.Editor</c> add-on. The editor is never active outside the
///     <c>Development</c> environment, never active during a static export (<c>--bevel-build</c>), and strictly
///     loopback-only regardless of <see cref="BevelDevToolsOptions.AllowRemote" />.
/// </summary>
public sealed class BevelEditorOptions
{
    /// <summary>Turns the local data editor on or off in Development. Default <c>true</c>.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    ///     Optional IDE preset for the "Open in IDE" button in the drawer. Default <see cref="EditorIde.None" /> so
    ///     absolute filesystem paths are never included in API responses unless you opt in.
    /// </summary>
    public EditorIde Ide { get; set; } = EditorIde.None;

    /// <summary>
    ///     Custom IDE URI template overriding <see cref="Ide" />. Supports <c>{fullPath}</c> and <c>{line}</c>
    ///     placeholders (URL-encoded). Must use a custom non-web scheme (never <c>javascript:</c>, <c>data:</c>, or
    ///     <c>http(s):</c>).
    /// </summary>
    public string? IdeUriTemplate { get; set; }

    /// <summary>Maximum editable file size in bytes. Default 2 MB.</summary>
    public long MaxFileSizeBytes { get; set; } = 2 * 1024 * 1024;
}
