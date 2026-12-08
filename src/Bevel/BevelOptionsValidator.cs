using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>Validates option combinations that cannot be checked in a property setter (<c>BEVEL137</c>).</summary>
internal sealed class BevelOptionsValidator : IValidateOptions<BevelOptions>
{
    public ValidateOptionsResult Validate(string? name, BevelOptions options)
    {
        return options.IsTrailingSlashInvalid
            ? ValidateOptionsResult.Fail(BevelOptions.TrailingSlashInvalidMessage())
            : ValidateOptionsResult.Success;
    }
}
