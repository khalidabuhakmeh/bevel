using Bevel.Docs.Data;

namespace Bevel.Docs.Tests;

internal sealed class CollectingDiagnostics : IDocsDiagnostics
{
    public List<(bool IsError, string Code, string Message, string? File, int Line)> Items { get; } = [];

    public void Report(bool isError, string code, string message, string? file, int line, int column)
        => Items.Add((isError, code, message, file, line));
}

internal static class Pages
{
    public static DocPage Make(string path, string title, int order = 0, string md = "Body.",
        string description = "A description.")
        => new(title, description, Path.GetFileNameWithoutExtension(path), path, md, order);

    public static IReadOnlyList<DocPage> Build(IReadOnlyList<DocPage> items, CollectingDiagnostics? diagnostics = null,
        string? editBase = null)
        => DocsBuild.Build(items, editBase, diagnostics ?? new CollectingDiagnostics());

    /// <summary>Two sections (b has order 1, a has order 2) with pages and a sub-folder group.</summary>
    public static List<DocPage> Sample() =>
    [
        Make("index.md", "Home"),
        Make("a/_index.md", "A", 2),
        Make("a/zeta.md", "Zeta", 1),
        Make("a/alpha.md", "Alpha", 1),
        Make("a/first.md", "First", 0),
        Make("b/_index.md", "B", 1),
        Make("b/only.md", "Only"),
        Make("b/tour/_index.md", "Tour", 5),
        Make("b/tour/one.md", "One", 1),
        Make("b/tour/two.md", "Two", 2)
    ];
}
