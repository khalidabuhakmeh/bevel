namespace Bevel.Markdown;

/// <summary>
///     Renders one <see cref="MarkdownSegment" />: an HTML segment as markup, a component segment as the allow-listed
///     <c>[MarkdownComponent]</c> it names, with its string parameters converted to the component's parameter types.
/// </summary>
/// <remarks>
///     <para>
///         Preview: shape may change before 1.0.
///     </para>
///     <para>
///         This is the deferred-binding point for segments rendered ahead of time, for example by a prebuild pipeline with
///         <see cref="BevelMarkdownOptions.ComponentTags" /> set to <see cref="MarkdownComponentTags.Always" /> and stored as
///         strings in the site data. The component name and parameters are checked against the registry when the slot
///         renders; an unknown name or a bad parameter throws a <see cref="BevelMarkdownException" /> (BEVELMD003 or
///         BEVELMD005) that names <see cref="SourceName" /> and the file line (<see cref="MarkdownSegment.Line" /> plus
///         <see cref="LineOffset" />), so a static export fails. <see cref="MarkdownContent" /> uses this component for
///         every segment; use it directly when you render segments yourself.
///     </para>
/// </remarks>
public partial class MarkdownComponentSlot;
