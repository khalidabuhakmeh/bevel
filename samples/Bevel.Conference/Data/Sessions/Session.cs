namespace Bevel.Conference.Data;

#region sessions-record
[DataSource("Sessions", "./**/*.md", OrderBy = "Start")]
public sealed record Session(
    [Unique(IgnoreCase = true)] string Slug,
    string Title,
    #region schedule-group
    [GroupByDate("Days", GroupPeriod.Day, Format = "dddd, MMMM d")]
    DateTime Start,
    #endregion schedule-group
    int Minutes,
    string Room,
    string Summary,
    [Reference("Speakers")] Speaker Speaker,
    string RawMarkdown)
{
    public DateTime End => Start.AddMinutes(Minutes);
}
#endregion sessions-record
