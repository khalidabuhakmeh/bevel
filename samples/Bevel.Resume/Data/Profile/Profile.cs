namespace Bevel.Resume.Data;

[DataSource("Profile", "./profile.yaml")]
public sealed record Profile(
    string Name,
    string Role,
    string Avatar,
    string Headline,
    string Summary,
    string Location,
    string Timezone,
    string AvailabilityLabel,
    bool Available,
    string ResponseTime,
    string Email,
    string Website,
    string GithubUrl,
    string GithubHandle,
    string LinkedInUrl,
    string LinkedInHandle,
    IReadOnlyList<ServiceOffering> Services,
    IReadOnlyList<EducationItem> Education,
    string Disclaimer);

public sealed record ServiceOffering(string Title, string Scope, string Description);

public sealed record EducationItem(string School, string Degree, string Period);
