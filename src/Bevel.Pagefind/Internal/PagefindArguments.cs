namespace Bevel.Pagefind.Internal;

/// <summary>Builds the Pagefind command line. Every managed setting is passed explicitly (security review B3).</summary>
internal static class PagefindArguments
{
    /// <summary>
    ///     <c>--site</c>, <c>--output-subdir</c>, optional selectors/glob/language, then <see cref="BevelPagefindOptions.AdditionalArguments"/>.
    ///     Pagefind's CLI takes <c>--exclude-selectors</c> once per selector (documented as repeatable), so each selector is its own
    ///     flag; selectors may therefore contain commas. Result URLs are relative to <c>--site</c>: the UI must set
    ///     <c>base-url</c> to the site PathBase.
    /// </summary>
    public static List<string> Build(BevelPagefindOptions o, string outputDirectory)
    {
        var args = new List<string> { "--site", outputDirectory, "--output-subdir", o.OutputSubdirectory };
        if (!string.IsNullOrWhiteSpace(o.RootSelector)) { args.Add("--root-selector"); args.Add(o.RootSelector); }
        foreach (var s in o.ExcludeSelectors) { args.Add("--exclude-selectors"); args.Add(s); }
        if (!string.IsNullOrWhiteSpace(o.Glob)) { args.Add("--glob"); args.Add(o.Glob); }
        if (!string.IsNullOrWhiteSpace(o.ForceLanguage)) { args.Add("--force-language"); args.Add(o.ForceLanguage); }
        args.AddRange(o.AdditionalArguments);
        return args;
    }
}
