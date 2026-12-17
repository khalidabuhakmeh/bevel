namespace MinifyBenchmark.Site;

/// <summary>The three ways the sample site is exported. The page markup is identical in all of them; only the asset tags and minification differ.</summary>
public enum BenchModeKind
{
    /// <summary>No minification. 1 HTML page, 4 raw CSS files and 4 raw JS files.</summary>
    Before,

    /// <summary>Bevel.Minify minifies the HTML and every CSS/JS file, still 4 + 4 files.</summary>
    Assets,

    /// <summary>Bevel.Minify minifies the HTML and bundles CSS into <c>/css/all.css</c> and JS into <c>/js/app.js</c>.</summary>
    Bundled
}

/// <summary>Tells the layout which asset URLs to emit.</summary>
public sealed record BenchMode(BenchModeKind Kind)
{
    public bool IsBundled => Kind == BenchModeKind.Bundled;

    public static readonly string[] Styles = ["tokens", "base", "layout", "components"];
    public static readonly string[] Scripts = ["theme", "search", "components", "telemetry"];
}
