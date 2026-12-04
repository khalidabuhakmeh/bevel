namespace Bevel.Pagefind.Internal;

/// <summary>A completed Pagefind run: where it wrote, which binary version ran and how that binary was trusted.</summary>
internal sealed record PagefindIndexBuild(string OutputDirectory, string BundleDirectory, string? Version, PagefindTrust Trust);

/// <summary>Called after a successful Pagefind run so the dev index can be retained.</summary>
internal interface IPagefindIndexRetention
{
    Task RetainAsync(PagefindIndexBuild build, CancellationToken cancellationToken);
}
