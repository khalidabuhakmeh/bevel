namespace Bevel.Band.Data;

[DataSource("Merch", "./merch.yaml")]
public sealed record MerchItem(
    string Title,
    string Kind,
    string PriceDisplay,
    string Spec,
    string Status);
