namespace Bevel.Dealer.Data;

public sealed class ValidateVehicle(IHostEnvironment env) : IProcessor<Vehicle>
{
    public ProcessResult<Vehicle> Process(Vehicle v)
    {
        if (v.Year is < 1950 or > 2027)
            throw new InvalidOperationException($"Vehicle '{v.Slug}': year {v.Year} is outside allowed range.");
        if (v.PriceDollars <= 0)
            throw new InvalidOperationException($"Vehicle '{v.Slug}': priceDollars must be positive.");
        if (v.Mileage < 0)
            throw new InvalidOperationException($"Vehicle '{v.Slug}': mileage cannot be negative.");

        var disk = Path.Combine(env.ContentRootPath, "wwwroot", v.Image.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(disk))
            throw new InvalidOperationException($"Vehicle '{v.Slug}': missing image '{disk}'.");

        return v;
    }
}
