namespace Bevel.Announcement.Data;

[DataSource("Registry", "./registry.csv")]
public sealed record RegistryItem(
    string Title,
    string Category,
    string SuggestedAmount,
    string Note);
