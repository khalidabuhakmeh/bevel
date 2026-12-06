using Microsoft.Extensions.FileSystemGlobbing;
using Microsoft.Extensions.Options;

namespace Bevel.Images.Internal;

internal sealed class ImagesOptionsValidator : IValidateOptions<BevelImagesOptions>
{
    public ValidateOptionsResult Validate(string? name, BevelImagesOptions options)
    {
        var errors = Errors(options);
        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors.Select(static e => Diagnostics.Format(Diagnostics.InvalidOptions, e)));
    }

    internal static List<string> Errors(BevelImagesOptions o)
    {
        var errors = new List<string>();
        CheckWidths(o.Widths, "Widths", errors, allowNullOrEmptyMeansUnset: false);
        CheckQuality(o.Quality, "Quality", errors);
        CheckQuality(o.AvifQuality, "AvifQuality", errors);
        if (string.IsNullOrWhiteSpace(o.Sizes)) errors.Add("Sizes cannot be empty.");
        if (o.MarkdownSizes is not null && string.IsNullOrWhiteSpace(o.MarkdownSizes))
            errors.Add("MarkdownSizes cannot be empty or whitespace (use null to fall back to Sizes).");
        if (o.MaxSourcePixels <= 0) errors.Add("MaxSourcePixels must be greater than zero.");

        var i = 0;
        foreach (var entry in o.Rules)
        {
            var label = $"Rules[{i++}] ('{entry.Glob}')";
            if (!IsValidGlob(entry.Glob, out var why)) errors.Add($"{label}: {why}");
            if (entry.Rule.Quality is { } q) CheckQuality(q, label + " Quality", errors);
            if (entry.Rule.AvifQuality is { } aq) CheckQuality(aq, label + " AvifQuality", errors);
            if (entry.Rule.Sizes is not null && string.IsNullOrWhiteSpace(entry.Rule.Sizes))
                errors.Add($"{label} Sizes cannot be empty or whitespace.");
            if (entry.Rule.Widths is not null) CheckWidths(entry.Rule.Widths, label + " Widths", errors, false);
        }

        return errors;
    }

    internal static bool IsValidGlob(string? glob, out string why)
    {
        why = "";
        if (string.IsNullOrWhiteSpace(glob))
        {
            why = "glob cannot be empty.";
            return false;
        }

        var g = Normalize(glob);
        if (g.Length == 0 || g.Split('/').Any(static s => s == ".."))
        {
            why = "glob must be a site-relative URL path pattern such as /posts/**/x.png and must not contain '..'.";
            return false;
        }

        if (g.Contains("://", StringComparison.Ordinal))
        {
            why = "glob must not be an absolute URL.";
            return false;
        }

        try
        {
            new Matcher(StringComparison.OrdinalIgnoreCase).AddInclude(g);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            why = $"glob is not valid ({e.Message}).";
            return false;
        }

        return true;
    }

    internal static string Normalize(string glob) => glob.Trim().Replace('\\', '/').TrimStart('/');

    private static void CheckQuality(int q, string label, List<string> errors)
    {
        if (q is < 1 or > 100) errors.Add($"{label} {q} must be between 1 and 100.");
    }

    private static void CheckWidths(IList<int>? w, string label, List<string> errors, bool allowNullOrEmptyMeansUnset)
    {
        if (w is null || w.Count == 0)
        {
            if (!allowNullOrEmptyMeansUnset) errors.Add($"{label} cannot be empty.");
            return;
        }

        foreach (var v in w.Where(static v => v <= 0).Distinct())
            errors.Add($"{label} entry {v} must be greater than zero.");
        if (!ImageLimits.WidthsAreWithinLimits([.. w.Where(static v => v > 0).Distinct()], out var why))
            errors.Add($"{label} {why}");
    }
}
