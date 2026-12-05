namespace Bevel.Ecommerce.Data;

/// <summary>
///     Fails the build on data a shop must never ship: a non-positive or absurd price, a missing alt text, a SKU that
///     is unsafe for the cart's storage format, or a currency the demo does not support.
/// </summary>
#region validate-product
public sealed class ValidateProduct(IHostEnvironment env) : IProcessor<Product>
{
    public const int MaxPriceCents = 10_000_000; // $100,000.00: far below Number.MAX_SAFE_INTEGER in the browser.

    public ProcessResult<Product> Process(Product p)
    {
        if (p.PriceCents is <= 0 or > MaxPriceCents)
            throw new InvalidOperationException($"Product '{p.Slug}': priceCents must be between 1 and {MaxPriceCents} (was {p.PriceCents}).");
        if (!System.Text.RegularExpressions.Regex.IsMatch(p.Sku, "^[A-Z0-9][A-Z0-9-]{2,31}$"))
            throw new InvalidOperationException($"Product '{p.Slug}': sku '{p.Sku}' must be 3-32 characters of A-Z, 0-9 and '-'.");
        if (string.IsNullOrWhiteSpace(p.ImageAlt))
            throw new InvalidOperationException($"Product '{p.Slug}': imageAlt is required.");
        if (p.Currency != "USD")
            throw new InvalidOperationException($"Product '{p.Slug}': only USD is supported by this sample (was '{p.Currency}').");
        if (!File.Exists(Path.Combine(env.ContentRootPath, "wwwroot", "img", "products", p.Image)))
            throw new InvalidOperationException($"Product '{p.Slug}': image 'wwwroot/img/products/{p.Image}' does not exist.");
        return p;
    }
}
#endregion validate-product
