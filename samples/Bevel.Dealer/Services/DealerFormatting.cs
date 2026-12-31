using System.Globalization;

namespace Bevel.Dealer.Services;

/// <summary>Currency, odometer, and monthly financing formatters shared across showroom pages.</summary>
public static class DealerFormatting
{
    public static string Price(int dollars) =>
        string.Format(CultureInfo.InvariantCulture, "${0:N0}", dollars);

    public static string Mileage(int miles) =>
        string.Format(CultureInfo.InvariantCulture, "{0:N0} mi", miles);

    // Uses the same standard amortization formula as wwwroot/js/dealer.js so initial SSR matches live updates.
    public static int MonthlyPayment(int priceDollars, int downPercent, double aprPercent, int termMonths)
    {
        var principal = priceDollars * (1.0 - downPercent / 100.0);
        if (principal <= 0 || termMonths <= 0) return 0;
        var monthlyRate = aprPercent / 100.0 / 12.0;
        if (monthlyRate <= 0) return (int)Math.Round(principal / termMonths);
        var payment = principal * monthlyRate / (1.0 - Math.Pow(1.0 + monthlyRate, -termMonths));
        return (int)Math.Round(payment);
    }
}
