namespace Bevel.Dealer.Data;

/// <summary>Calculates showroom counts, price range, and average inspection score across available vehicles.</summary>
[DependsOn("Vehicles", "Makes", "Inspections")]
public sealed class InventoryStatsLoader : IBevelDataLoader<InventoryStats>
{
    public string Name => "Stats";

    public Task<InventoryStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var vehicles = context.Get<IReadOnlyList<Vehicle>>("Vehicles");
        var makes = context.Get<IReadOnlyList<Make>>("Makes");
        var inspections = context.Get<IReadOnlyList<InspectionItem>>("Inspections");

        var available = vehicles.Where(vehicle => vehicle.Available).ToList();
        var availableSlugs = new HashSet<string>(available.Select(vehicle => vehicle.Slug), StringComparer.OrdinalIgnoreCase);
        var scoresByVehicle = inspections
            .Where(item => availableSlugs.Contains(item.VehicleSlug))
            .GroupBy(item => item.VehicleSlug, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.Sum(item => item.Score))
            .ToList();

        var stats = new InventoryStats(
            AvailableCount: available.Count,
            SoldCount: vehicles.Count - available.Count,
            TotalValueDollars: available.Sum(vehicle => vehicle.PriceDollars),
            MinPriceDollars: available.Count > 0 ? available.Min(vehicle => vehicle.PriceDollars) : 0,
            MaxPriceDollars: available.Count > 0 ? available.Max(vehicle => vehicle.PriceDollars) : 0,
            AverageInspectionScore: scoresByVehicle.Count > 0 ? Math.Round(scoresByVehicle.Average(), 0) : 0,
            MakeCount: makes.Count);

        context.Log($"Inventory stats: {stats.AvailableCount} available, avg score {stats.AverageInspectionScore}/100.");
        return Task.FromResult(stats);
    }
}
