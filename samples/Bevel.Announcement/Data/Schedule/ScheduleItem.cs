namespace Bevel.Announcement.Data;

// CSV rows grouped by Day (Friday, Saturday, Sunday) while preserving Order within each day.
[DataSource("Schedule", "./schedule.csv", OrderBy = "Order asc")]
public sealed record ScheduleItem(
    int Order,
    [GroupBy("Days", Key = "Title")] string Day,
    string DateIso,
    string Time,
    string Title,
    string Location,
    string Attire,
    string Notes);
