namespace Bevel.Marketing.Data;

[DataSource("Product", "./product.toml")]
public sealed record ProductConfig(
    string Name,
    string Tagline,
    string Headline,
    string Subhead,
    string CurrentVersion,
    string ReleaseDate,
    string InstallCommand,
    string DocsUrl,
    string RepoUrl,
    string ContactEmail,
    string PrimaryCta,
    string SecondaryCta,
    string Disclaimer,
    IReadOnlyList<ReleaseLedgerStep> LedgerSteps,
    IReadOnlyList<CustomerQuote> Quotes);

public sealed record ReleaseLedgerStep(
    string Stage,
    string Detail,
    string Duration,
    string Status);

public sealed record CustomerQuote(
    string Quote,
    string Author,
    string Role,
    string Company);
