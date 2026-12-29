using Bevel.Dealer.Data;

namespace Bevel.Dealer.Services;

public static class InventoryJson
{
    public static object Build(ISiteData data, ISiteLinks links) =>
        data.Vehicles.Select(v => new
        {
            v.Slug,
            v.StockNumber,
            Title = v.FullTitle,
            v.Year,
            Make = v.Make.Name,
            MakeSlug = v.Make.Slug,
            v.Model,
            v.Trim,
            v.BodyStyle,
            v.PriceDollars,
            v.Mileage,
            v.Engine,
            v.Transmission,
            v.Drivetrain,
            v.Available,
            v.Featured,
            v.Summary,
            InspectionScore = data.Inspections.Where(i => i.VehicleSlug == v.Slug).Sum(i => i.Score),
            Url = links.AbsoluteUrl(links.To(v))
        });
}
