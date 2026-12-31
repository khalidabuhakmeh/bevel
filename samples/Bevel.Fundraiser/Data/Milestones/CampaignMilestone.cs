namespace Bevel.Fundraiser.Data;

[DataSource("Milestones", "./milestones.yaml", OrderBy = "ThresholdDollars asc")]
public sealed record CampaignMilestone(
    int ThresholdDollars,
    string Title,
    string Description);
