namespace Bevel.Fundraiser.Data;

[DataSource("Campaign", "./campaign.toml")]
public sealed record CampaignConfig(
    string Title,
    string ShortName,
    string Tagline,
    string Summary,
    string Organizer,
    string CityState,
    string Address,
    string ContactEmail,
    int GoalDollars,
    DateOnly LaunchDate,
    DateOnly EndDate,
    string Disclaimer);
