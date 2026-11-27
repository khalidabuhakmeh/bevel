namespace Strop.SampleBlog.Data;

[StropDataSource("Navigation", "./navigation.xml", Element = "link", Order = 3)]
public sealed record NavItem(
    string Label = "",
    string Href = "/",
    string Location = "header");
