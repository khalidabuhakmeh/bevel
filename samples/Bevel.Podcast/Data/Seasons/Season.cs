namespace Bevel.Podcast.Data;

[DataSource("Seasons", "./seasons.yaml", OrderBy = "Number desc")]
public sealed record Season(
    [Unique] int Number,
    string Title,
    string Year,
    string Description);
