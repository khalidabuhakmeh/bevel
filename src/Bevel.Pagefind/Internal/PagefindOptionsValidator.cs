using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace Bevel.Pagefind.Internal;

internal sealed partial class PagefindOptionsValidator : IValidateOptions<BevelPagefindOptions>
{
    private static readonly string[] ManagedFlags =
        ["--site", "--output-subdir", "--output-path", "--root-selector", "--exclude-selectors", "--glob", "--force-language", "--service", "--serve"];

    [GeneratedRegex("^[A-Za-z0-9._-]+$")]
    private static partial Regex SubdirPattern();

    [GeneratedRegex(@"^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$")]
    private static partial Regex VersionPattern();

    [GeneratedRegex("^[0-9a-fA-F]{64}$")]
    private static partial Regex Sha256Pattern();

    public ValidateOptionsResult Validate(string? name, BevelPagefindOptions options)
    {
        var errors = Errors(options);
        return errors.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(errors.Select(static e => Diagnostics.Format(Diagnostics.InvalidOptions, e)));
    }

    internal static List<string> Errors(BevelPagefindOptions o)
    {
        var errors = new List<string>();

        var sub = o.OutputSubdirectory;
        if (string.IsNullOrWhiteSpace(sub))
        {
            errors.Add("OutputSubdirectory cannot be empty.");
        }
        else if (sub is "." or ".." || !SubdirPattern().IsMatch(sub))
        {
            errors.Add($"OutputSubdirectory '{sub}' must be a single folder name using only letters, digits, '.', '_' or '-' (not '.' or '..').");
        }

        if (!PagefindDevIndexPaths.IsValidRelative(o.DevIndexDirectory))
        {
            errors.Add($"DevIndexDirectory '{o.DevIndexDirectory}' must be a relative path without '..'.");
        }

        if (o.ExcludeSelectors is null)
        {
            errors.Add("ExcludeSelectors cannot be null.");
        }
        else if (o.ExcludeSelectors.Any(string.IsNullOrWhiteSpace))
        {
            errors.Add("ExcludeSelectors cannot contain empty or whitespace entries.");
        }

        if (o.AdditionalArguments is null)
        {
            errors.Add("AdditionalArguments cannot be null.");
        }
        else
        {
            foreach (var arg in o.AdditionalArguments)
            {
                if (arg is null || !arg.StartsWith("--", StringComparison.Ordinal))
                {
                    errors.Add($"AdditionalArguments entry '{arg}' must start with '--'; only --flag and --flag=value forms are allowed.");
                    continue;
                }

                var flag = arg.Split('=', 2)[0];
                if (ManagedFlags.Contains(flag, StringComparer.Ordinal))
                    errors.Add($"AdditionalArguments contains '{arg}', but {flag} is managed by Bevel.Pagefind; use the matching option instead.");
            }
        }

        if (o.Timeout <= TimeSpan.Zero)
        {
            errors.Add("Timeout must be greater than zero.");
        }

        if (o.Version is not null && !VersionPattern().IsMatch(o.Version))
        {
            errors.Add($"Version '{o.Version}' must look like 1.2.3 or 1.2.3-beta.1.");
        }

        if (o.Sha256 is not null && !Sha256Pattern().IsMatch(o.Sha256))
        {
            errors.Add("Sha256 must be 64 hexadecimal characters.");
        }

        return errors;
    }
}
