namespace Bevel.Announcement.Data;

public sealed record WeekendSummary(int EventCount, int LodgingOptions, int StoryCount, int RegistryFunds);

[DependsOn("Schedule", "Lodging", "Stories", "Registry")]
public sealed class WeekendSummaryLoader : IBevelDataLoader<WeekendSummary>
{
    public string Name => "Summary";

    public Task<WeekendSummary> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new WeekendSummary(
            EventCount: context.Get<IReadOnlyList<ScheduleItem>>("Schedule").Count,
            LodgingOptions: context.Get<LodgingFile>("Lodging").Items.Count,
            StoryCount: context.Get<IReadOnlyList<StoryChapter>>("Stories").Count,
            RegistryFunds: context.Get<IReadOnlyList<RegistryItem>>("Registry").Count));
    }
}
