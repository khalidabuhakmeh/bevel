namespace Bevel.Ecommerce.Services;

/// <summary>Limits the cart script enforces. They travel to the browser inside catalog.json.</summary>
public static class CartRules
{
    public const int MaxQuantity = 10;
    public const int MaxLines = 20;
    public const string Currency = "USD";
    public const string Locale = "en-US";
}
