using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>Validates option combinations and constraints that cannot be checked in a property setter.</summary>
internal sealed class BevelOptionsValidator : IValidateOptions<BevelOptions>
{
    public ValidateOptionsResult Validate(string? name, BevelOptions options)
    {
        var failures = new List<string>();
        if (options.IsTrailingSlashInvalid)
            failures.Add(BevelOptions.TrailingSlashInvalidMessage());
        options.Fingerprinting.Validate(failures);
        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
