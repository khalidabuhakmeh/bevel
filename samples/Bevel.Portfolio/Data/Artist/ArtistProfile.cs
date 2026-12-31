namespace Bevel.Portfolio.Data;

[DataSource("Artist", "./artist.yaml")]
public sealed record ArtistProfile(
    string Name,
    string StudioName,
    string Location,
    string Headline,
    string Bio,
    string Statement,
    string Email,
    string StudioHours,
    string Representation,
    string CommissionLeadTime,
    string Disclaimer);
