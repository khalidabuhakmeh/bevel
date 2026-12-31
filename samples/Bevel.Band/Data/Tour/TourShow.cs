namespace Bevel.Band.Data;

[DataSource("Tour", "./tour.csv", OrderBy = "Date asc")]
public sealed record TourShow(
    DateOnly Date,
    string City,
    string Venue,
    string Support,
    string Status,
    string DoorsTime,
    string PriceDisplay,
    string TicketUrl);
