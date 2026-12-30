using Bevel.Dealer.Data;

namespace Bevel.Dealer.Services;

/// <summary>Builds the /inventory.json feed exported from vehicle Markdown and inspection CSV rows.</summary>
public static class InventoryJson
{
    public static object Build(ISiteData data, ISiteLinks links) =>
        data.Vehicles.Select(vehicle => new
        {
            vehicle.Slug,
            vehicle.StockNumber,
            Title = vehicle.FullTitle,
            vehicle.Year,
            Make = vehicle.Make.Name,
            MakeSlug = vehicle.Make.Slug,
            vehicle.Model,
            vehicle.Trim,
            vehicle.BodyStyle,
            vehicle.PriceDollars,
            vehicle.Mileage,
            vehicle.Engine,
            vehicle.Transmission,
            vehicle.Drivetrain,
            vehicle.Available,
            vehicle.Featured,
            vehicle.Summary,
            InspectionScore = data.Inspections.Where(item => item.VehicleSlug == vehicle.Slug).Sum(item => item.Score),
            Url = links.AbsoluteUrl(links.To(vehicle))
        });
}
