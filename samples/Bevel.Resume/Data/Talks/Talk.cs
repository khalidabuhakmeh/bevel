namespace Bevel.Resume.Data;

[DataSource("Talks", "./talks.jsonl", OrderBy = "Date desc")]
public sealed record Talk(
    string Title,
    string Event,
    string Location,
    DateOnly Date,
    string Topic,
    string Url);
