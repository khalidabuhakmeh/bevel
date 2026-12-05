using System.Reflection;
using Markdig;
using Markdig.Extensions.MediaLinks;
using Markdig.Renderers;
using Markdig.Renderers.Html.Inlines;

namespace Bevel.Markdown.Internal;

/// <summary>
///     Recognises Markdig's own media-link try-writer (and nothing else), so it can be asked about an image on a scratch
///     renderer without running unknown code. It is accepted only when ALL of these hold:
///     the delegate target's exact type is <see cref="MediaLinkExtension"/> (not a subclass), the delegate's method is the
///     very method a freshly built <see cref="MediaLinkExtension"/> registers (found by asking Markdig, not by name), and
///     every host provider in its options is defined in Markdig's own assembly. On Unix a site-rooted "/a.jpg" parses as
///     an absolute file URI, so the writer would consult the host providers for it; a user-supplied one must not run.
///     If the reference method cannot be found, nothing is accepted, so a Markdig change can only make this stricter.
/// </summary>
internal static class BuiltInMediaWriter
{
    private static readonly MethodInfo? Reference = FindReference();

    public static bool IsBuiltIn(LinkInlineRenderer.TryWriteDelegate writer) =>
        Reference is not null
        && writer.Target is { } target
        && target.GetType() == typeof(MediaLinkExtension)
        && writer.Method.Equals(Reference)
        && ((MediaLinkExtension)target).Options.Hosts.All(static h => h.GetType().Assembly == typeof(MediaLinkExtension).Assembly);

    private static MethodInfo? FindReference()
    {
        try
        {
            var renderer = new HtmlRenderer(new StringWriter());
            new MediaLinkExtension().Setup(new MarkdownPipelineBuilder().Build(), renderer);
            var writers = renderer.ObjectRenderers.FindExact<LinkInlineRenderer>()?.TryWriters;
            return writers is { Count: 1 } ? writers[0].Method : null;
        }
        catch
        {
            return null;
        }
    }
}
