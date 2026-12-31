namespace Bevel.Classifieds.Data;

/// <summary>Fails the build if a listing's IsFree flag disagrees with its PriceDollars value.</summary>
public sealed class ValidateListing : IProcessor<Listing>
{
    public ProcessResult<Listing> Process(Listing listing)
    {
        if (listing.IsFree && listing.PriceDollars != 0)
            throw new InvalidOperationException($"Listing '{listing.Slug}' is marked Free but has a non-zero price.");

        if (!listing.IsFree && listing.PriceDollars <= 0)
            throw new InvalidOperationException($"Listing '{listing.Slug}' must be marked Free or have a positive price.");

        return listing;
    }
}
