namespace Bevel.Resume.Data;

/// <summary>
///     Fails the build if a role entry omits a company, title, or highlights.
/// </summary>
public sealed class ValidateRole : IProcessor<Role>
{
    public ProcessResult<Role> Process(Role role)
    {
        if (string.IsNullOrWhiteSpace(role.Company))
            throw new InvalidOperationException($"Role '{role.Slug}': company is required.");
        if (string.IsNullOrWhiteSpace(role.Title))
            throw new InvalidOperationException($"Role '{role.Slug}': title is required.");
        if (role.Highlights.Count == 0)
            throw new InvalidOperationException($"Role '{role.Slug}': add at least one highlight.");
        return role;
    }
}
