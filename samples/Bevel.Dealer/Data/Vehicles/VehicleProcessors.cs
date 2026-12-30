namespace Bevel.Dealer.Data;

/// <summary>Fails the build if a vehicle has invalid year, price, or mileage, or a missing photo on disk.</summary>
public sealed class ValidateVehicle(IHostEnvironment env) : IProcessor<Vehicle>
{
    public ProcessResult<Vehicle> Process(Vehicle vehicle)
    {
        if (vehicle.Year is < 1950 or > 2027)
            throw new InvalidOperationException($"Vehicle '{vehicle.Slug}': year {vehicle.Year} is outside allowed range.");
        if (vehicle.PriceDollars <= 0)
            throw new InvalidOperationException($"Vehicle '{vehicle.Slug}': priceDollars must be positive.");
        if (vehicle.Mileage < 0)
            throw new InvalidOperationException($"Vehicle '{vehicle.Slug}': mileage cannot be negative.");

        var imagePath = Path.Combine(env.ContentRootPath, "wwwroot", vehicle.Image.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(imagePath))
            throw new InvalidOperationException($"Vehicle '{vehicle.Slug}': missing image '{imagePath}'.");

        return vehicle;
    }
}
