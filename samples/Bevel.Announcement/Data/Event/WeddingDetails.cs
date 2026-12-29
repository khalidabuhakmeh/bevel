namespace Bevel.Announcement.Data;

[DataSource("Wedding", "./wedding.yaml")]
public sealed record WeddingDetails(
    string CoupleShort,
    string CoupleFull,
    string DateDisplay,
    DateOnly WeddingDate,
    string CityState,
    string VenueName,
    string VenueStreet,
    string VenueCity,
    string VenueRegion,
    string VenuePostal,
    string DressCode,
    string RsvpEmail,
    string RsvpDeadline,
    string HeroCaption,
    string Disclaimer);
