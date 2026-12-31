namespace Bevel.Marketing.Data;

/// <summary>Fails the build if a changelog entry omits its version or summary.</summary>
public sealed class ValidateChangelog : IProcessor<ChangelogEntry>
{
    public ProcessResult<ChangelogEntry> Process(ChangelogEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Version))
            throw new InvalidOperationException($"Changelog entry '{entry.Slug}' is missing a version string.");

        if (string.IsNullOrWhiteSpace(entry.Summary))
            throw new InvalidOperationException($"Changelog entry '{entry.Slug}' needs a one-line summary.");

        return entry;
    }
}
