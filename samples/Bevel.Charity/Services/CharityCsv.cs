using System.Text;
using Bevel.Charity.Data;

namespace Bevel.Charity.Services;

/// <summary>Serializes the Form 990 history to /annual-report.csv.</summary>
public static class CharityCsv
{
    public static string BuildAnnualReport(ISiteData data)
    {
        var sb = new StringBuilder();
        sb.AppendLine("FiscalYear,TotalRevenueDollars,RestorationDollars,ScienceDollars,AdministrationDollars,FundraisingDollars,ProgramPercent,AcresRestored,TreesPlanted");
        foreach (var row in data.Financials)
        {
            sb.AppendLine($"{row.FiscalYear},{row.TotalRevenueDollars},{row.RestorationDollars},{row.ScienceDollars},{row.AdministrationDollars},{row.FundraisingDollars},{row.ProgramPercent},{row.AcresRestored},{row.TreesPlanted}");
        }

        return sb.ToString();
    }
}
