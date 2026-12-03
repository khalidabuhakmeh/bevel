using Bevel.SocialCards;

// Recipe example: SocialCardData plus two fields of your own.
public record PostCardData : SocialCardData
{
    public string? Author { get; init; }
    public int ReadingMinutes { get; init; }
}
