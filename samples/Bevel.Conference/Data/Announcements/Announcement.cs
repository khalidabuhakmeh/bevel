namespace Bevel.Conference.Data;

#region announcement-record
// JSON Lines is built into Bevel: one JSON object per line, no package needed.
[DataSource("Announcements", "./announcements.jsonl", OrderBy = "Date desc")]
public sealed record Announcement([property: Unique] string Id, string Date, string Text);
#endregion announcement-record
