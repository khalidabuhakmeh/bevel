namespace Bevel.Pagefind;

/// <summary>Options for Bevel.Pagefind. Validated at startup; invalid values fail with BEVEL117.</summary>
public sealed class BevelPagefindOptions
{
    /// <summary>Runs the indexer after each successful export. Default <c>true</c>.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Folder under the export root that receives the index (<c>--output-subdir</c>). Default <c>pagefind</c>. Must be a relative path without <c>..</c>.</summary>
    public string OutputSubdirectory { get; set; } = "pagefind";

    /// <summary>CSS selector for the element to index (<c>--root-selector</c>). <c>null</c> uses Pagefind's default.</summary>
    public string? RootSelector { get; set; }

    /// <summary>CSS selectors to leave out of the index (<c>--exclude-selectors</c>). Entries must not be blank.</summary>
    public IList<string> ExcludeSelectors { get; set; } = new List<string>();

    /// <summary>Glob of files to index (<c>--glob</c>). <c>null</c> uses Pagefind's default.</summary>
    public string? Glob { get; set; }

    /// <summary>Forces one language for every page (<c>--force-language</c>), for example <c>en</c>.</summary>
    public string? ForceLanguage { get; set; }

    /// <summary>Extra command-line arguments passed to Pagefind after the managed ones. Managed flags (<c>--site</c>, <c>--output-subdir</c>, <c>--output-path</c>, <c>--root-selector</c>, <c>--exclude-selectors</c>, <c>--glob</c>, <c>--force-language</c>) are rejected.</summary>
    public IList<string> AdditionalArguments { get; set; } = new List<string>();

    /// <summary>Path to a Pagefind executable you trust. When set, nothing is downloaded.</summary>
    public string? BinaryPath { get; set; }

    /// <summary>Directory for downloaded binaries. <c>null</c> uses the per-user cache location.</summary>
    public string? CacheDirectory { get; set; }

    /// <summary>Forbids network access; fails if no cached binary exists. Default <c>false</c>.</summary>
    public bool Offline { get; set; }

    /// <summary>Where the last built index is kept for development, relative to the content root. Default <c>obj/bevel/pagefind-dev</c>.</summary>
    public string DevIndexDirectory { get; set; } = "obj/bevel/pagefind-dev";

    /// <summary>Serves the last built index (possibly stale) under the Development environment. Default <c>true</c>; has no effect elsewhere.</summary>
    public bool ServeDevIndex { get; set; } = true;

    /// <summary>Maximum time Pagefind may run before it is stopped. Default 5 minutes.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Pagefind version to use instead of the pinned one, for example <c>1.7.0</c>. <c>null</c> uses the pinned version. Needs <see cref="Sha256"/> to be verified.</summary>
    public string? Version { get; set; }

    /// <summary>Expected SHA-256 (64 hex characters) of the release archive for this platform. Used for an overridden <see cref="Version"/>.</summary>
    public string? Sha256 { get; set; }
}
