using System.Collections.Concurrent;
using System.Net;
using Markdig.Syntax;
using Markdig.Helpers;

namespace Bevel.Docs.Data.Markdown;

/// <summary>
///     Registry of known <c>::: name</c> containers. Every extension that handles a container calls
///     <see cref="Register" /> from its <c>Setup</c>; <see cref="ContainerValidationExtension" /> fails the build for any
///     other name. Add your own container name here when you add a container extension.
/// </summary>
public static class DocsContainers
{
    private static readonly ConcurrentDictionary<string, byte> Known = new(StringComparer.OrdinalIgnoreCase);

    public static void Register(string name) => Known[name] = 0;

    public static bool IsKnown(string? name) => name is not null && Known.ContainsKey(name);

    public static IReadOnlyList<string> Names => Known.Keys.Order(StringComparer.Ordinal).ToList();
}

/// <summary>Shared helpers for the block extensions: raw HTML blocks and in-place replacement.</summary>
internal static class ComponentBlocks
{
    public static string Esc(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

    public static HtmlBlock Html(string html)
    {
        var lines = new StringLineGroup(1);
        lines.Add(new StringSlice(html));
        return new HtmlBlock(null) { Lines = lines };
    }

    public static string Icon(string name) => $"<span class=\"icon\" aria-hidden=\"true\">{Esc(name)}</span>";

    /// <summary>Detaches <paramref name="block" /> from its parent and puts <paramref name="replacement" /> in its place.</summary>
    public static void Replace(Block block, IReadOnlyList<Block> replacement)
    {
        var parent = block.Parent;
        if (parent is null) return;
        var index = parent.IndexOf(block);
        parent.RemoveAt(index);
        foreach (var item in replacement)
            parent.Insert(index++, item);
    }

    /// <summary>Removes every child so it can be re-parented.</summary>
    public static List<Block> Detach(ContainerBlock container)
    {
        var children = container.ToList();
        for (var i = children.Count - 1; i >= 0; i--)
            container.RemoveAt(i);
        return children;
    }
}
