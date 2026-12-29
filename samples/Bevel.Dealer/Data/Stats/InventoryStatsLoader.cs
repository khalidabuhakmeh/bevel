namespace Bevel.Dealer.Data;

[DependsOn("Vehicles", "Makes", "Inspections")]
public sealed class InventoryStatsLoader : IBevelDataLoader<InventoryStats>
{
    public string Name => "Stats";

    public Task<InventoryStats> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        var vehicles = context.Get<IReadOnlyList<Vehicle>>("Vehicles");
        var makes = context.Get<IReadOnlyList<Make>>("Makes");
        var inspections = context.Get<IReadOnlyList<InspectionItem>>("Inspections");

        var available = vehicles.Where(v => v.Available).ToList();
        var availableSlugs = new HashSet<string>(available.Select(v => v.Slug), StringComparer.OrdinalIgnoreCase);
        var perCar = inspections
            .Where(i => availableSlugs.Contains(i.VehicleSlug))
            .GroupBy(i => i.VehicleSlug, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Sum(x => x.Score))
            .ToList();

        var stats = new InventoryStats(
            AvailableCount: available.Count,
            SoldCount: vehicles.Count - available.Count,
            TotalValueDollars: available.Sum(v => v.PriceDollars),
            MinPriceDollars: available.Count > 0 ? available.Min(v => v.PriceDollars) : 0,
            MaxPriceDollars: available.Count > 0 ? available.Max(v => v.PriceDollars) : 0,
            AverageInspectionScore: perCar.Count > 0 ? Math.Round(perCar.Average(), 0) : 0,
            MakeCount: makes.Count);

        context.Log($"Inventory stats: {stats.AvailableCount} available, avg score {stats.AverageInspectionScore}/100.");
        return Task.FromResult(stats);
    }
}
