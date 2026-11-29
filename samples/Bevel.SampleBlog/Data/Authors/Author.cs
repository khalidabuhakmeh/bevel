namespace Bevel.SampleBlog.Data;

[DataSource("Authors", "./authors.json")]
public sealed record Author(
    [Unique(IgnoreCase = true)] string Id,
    string Name,
    string Role,
    string Bio,
    [Unique(IgnoreCase = true)] string Handle);
