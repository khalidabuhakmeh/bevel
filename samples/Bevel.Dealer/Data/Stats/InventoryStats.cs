namespace Bevel.Dealer.Data;

public sealed record InventoryStats(
    int AvailableCount,
    int SoldCount,
    int TotalValueDollars,
    int MinPriceDollars,
    int MaxPriceDollars,
    double AverageInspectionScore,
    int MakeCount);
