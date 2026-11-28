namespace Bevel.SampleBlog.Data;

[DataSource("Navigation", "./navigation.xml", Element = "link", LoadOrder = 3)]
public sealed record NavItem(
    string Label = "",
    string Href = "/",
    string Location = "header");
