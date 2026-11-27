namespace Strop.SampleBlog.Data;

[StropDataSource("Authors", "./authors.json", Order = 2)]
public sealed record Author(
    string Id,
    string Name,
    string Role,
    string Bio,
    string Initials,
    string Handle);
