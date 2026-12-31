namespace Bevel.Charity.Data;

[DataSource("Org", "./organization.yaml")]
public sealed record OrgConfig(
    string Name,
    string ShortName,
    string Tagline,
    string Mission,
    string Ein,
    string MailingAddress,
    string Email,
    string Phone,
    string CityRegion,
    string Disclaimer,
    IReadOnlyList<DonationTier> DonationTiers);

public sealed record DonationTier(
    int AmountDollars,
    string ImpactLine,
    int Seedlings,
    int FeetStreamBank);
