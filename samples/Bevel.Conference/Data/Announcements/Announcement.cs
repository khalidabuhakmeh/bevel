namespace Bevel.Conference.Data;

// JSON Lines is built into Bevel: one JSON object per line, no package needed.
[DataSource("Announcements", "./announcements.jsonl", OrderBy = "Date desc")]
public sealed record Announcement([property: Unique] string Id, string Date, string Text);
