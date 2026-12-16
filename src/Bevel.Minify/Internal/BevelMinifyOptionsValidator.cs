using Microsoft.Extensions.Options;

namespace Bevel.Minify.Internal;

/// <summary>Validates <see cref="BevelMinifyOptions" />.</summary>
internal sealed class BevelMinifyOptionsValidator : IValidateOptions<BevelMinifyOptions>
{
    public ValidateOptionsResult Validate(string? name, BevelMinifyOptions options)
    {
        var failures = new List<string>();
        if (!Enum.IsDefined(options.OnError))
            failures.Add($"OnError '{options.OnError}' is not a valid BevelMinifyErrorPolicy.");
        if (options.MaxInputBytes <= 0) failures.Add("MaxInputBytes must be greater than zero.");
        if (options.Exclude is null) failures.Add("Exclude must not be null.");
        else
            foreach (var raw in options.Exclude)
            {
                var p = raw?.Trim().Replace('\\', '/');
                if (string.IsNullOrEmpty(p))
                    failures.Add("Exclude contains an empty glob.");
                else if (p.StartsWith('/') || Path.IsPathRooted(p) || p.Split('/').Any(static s => s == ".."))
                    failures.Add($"Exclude glob '{raw}' must be relative and must not start with '/' or contain '..'.");
            }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures.Select(static f => "Bevel.Minify: " + f));
    }
}
