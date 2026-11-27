namespace Strop.SampleBlog.Data;

[DataSource("Authors", "./authors.json", LoadOrder = 2)]
public sealed record Author(
    string Id,
    string Name,
    string Role,
    string Bio,
    string Initials,
    string Handle);
