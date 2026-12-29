namespace Bevel.Podcast.Data;

public sealed record ShowStats(
    int EpisodeCount,
    int TotalMinutes,
    int GuestCount,
    int SeasonCount,
    int TopicCount);
