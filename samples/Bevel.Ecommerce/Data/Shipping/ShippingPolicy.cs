namespace Bevel.Ecommerce.Data;

#region shipping-record
// TOML: a file is one object. Prices stay in integer cents, like the products.
[DataSource("Shipping", "./shipping.toml")]
public sealed record ShippingPolicy(
    string Name,
    int FlatRateCents,
    int FreeOverCents,
    string Handling,
    string Transit,
    string Notice,
    IReadOnlyList<string> Notes);
#endregion shipping-record
