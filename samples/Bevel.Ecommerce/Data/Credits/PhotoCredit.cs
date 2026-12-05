namespace Bevel.Ecommerce.Data;

#region credit-record
// CSV: each row is one photograph. Bevel.Formats reads the file; the header names bind to the record members.
[DataSource("Credits", "./photos.csv", OrderBy = "File")]
public sealed record PhotoCredit(
    string File,
    string PhotoId,
    string Subject,
    string Creator,
    string CreatorUrl,
    string SourceUrl,
    string License,
    string LicenseUrl,
    string Downloaded,
    string UsedFor);
#endregion credit-record
