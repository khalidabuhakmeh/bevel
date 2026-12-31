namespace Bevel.Resume.Data;

[DataSource("Skills", "./skills.csv", OrderBy = "Category, Order")]
public sealed record SkillEntry(
    string Name,
    [GroupBy("Categories", Key = "Name", OrderBy = "Count desc, Text")] string Category,
    string Level,
    int Years,
    int Order);
