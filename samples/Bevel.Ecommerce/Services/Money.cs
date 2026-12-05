namespace Bevel.Ecommerce.Services;

/// <summary>Integer-cent money, formatted without culture surprises (the sample is USD only).</summary>
public static class Money
{
    public static string Format(int cents)
    {
        var sign = cents < 0 ? "-" : "";
        var abs = Math.Abs((long)cents);
        return $"{sign}${abs / 100:N0}.{abs % 100:00}";
    }

    /// <summary>Schema.org wants a decimal price; it is derived from cents, never stored.</summary>
    public static decimal ToDecimal(int cents) => cents / 100m;
}
