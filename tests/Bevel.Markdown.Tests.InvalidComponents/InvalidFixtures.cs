using Microsoft.AspNetCore.Components;

namespace Bevel.Markdown.Tests.InvalidComponents;

[MarkdownComponent] public sealed class NotComponent { }

[MarkdownComponent] public sealed class badName : ComponentBase { }

[MarkdownComponent] public sealed class ReqFragment : ComponentBase { [Parameter, EditorRequired] public RenderFragment? Body { get; set; } }

[MarkdownComponent("Dup")] public sealed class Dup1 : ComponentBase { }

[MarkdownComponent("Dup")] public sealed class Dup2 : ComponentBase { }

[MarkdownComponent] public abstract class Abstract : ComponentBase { }

[MarkdownComponent("lower")] public sealed class BadAlias : ComponentBase { }

[MarkdownComponent] public sealed class GenericDef<T> : ComponentBase { }
