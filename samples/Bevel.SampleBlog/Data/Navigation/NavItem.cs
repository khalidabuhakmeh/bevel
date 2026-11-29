namespace Bevel.SampleBlog.Data;

public enum NavLocation
{
    Header,
    Footer
}

[DataSource("Navigation", "./navigation.xml", Element = "link")]
public sealed record NavItem(
    string Label,
    string Href,
    NavLocation Location = NavLocation.Header);
