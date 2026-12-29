namespace Bevel.Fundraiser.Data;

public sealed class ValidateUpdate : IProcessor<CampaignUpdate>
{
    public ProcessResult<CampaignUpdate> Process(CampaignUpdate update)
    {
        if (string.IsNullOrWhiteSpace(update.Title) || string.IsNullOrWhiteSpace(update.Summary))
            throw new InvalidOperationException($"Update '{update.Slug}' needs both a title and summary.");

        return update;
    }
}
