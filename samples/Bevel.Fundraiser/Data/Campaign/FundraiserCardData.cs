using Bevel.SocialCards;

namespace Bevel.Fundraiser.Data;

/// <summary>Strongly typed card payload rendered by FundraiserSocialCard.razor.</summary>
public sealed record FundraiserCardData : SocialCardData
{
    public int RaisedDollars { get; init; }
    public int GoalDollars { get; init; }
    public int PercentFunded { get; init; }
    public int BackerCount { get; init; }
    public string PhotoAsset { get; init; } = "img/hero-woodshop.jpg";
}
