using System.Globalization;

namespace Bevel.StructuredData.Internal;

/// <summary>
///     ISO 8601 formatting. <see cref="DateOnly"/> → <c>yyyy-MM-dd</c>. <see cref="DateTimeOffset"/> →
///     <c>yyyy-MM-ddTHH:mm:ss+hh:mm</c> (whole seconds; sub-second precision is dropped). <see cref="DateTime"/> Kind=Utc →
///     <c>…Z</c>; Local/Unspecified are wall-clock values in the supplied <see cref="TimeZoneInfo"/>, whose offset is computed
///     for that moment (so DST is honoured); with no time zone no offset is written and BEVEL121 is raised. Nothing is invented.
/// </summary>
internal static class DateFormatter
{
    private const string WithOffset = "yyyy-MM-dd'T'HH:mm:sszzz";
    private const string NoOffset = "yyyy-MM-dd'T'HH:mm:ss";

    public static string? Format(SchemaDate? date, TimeZoneInfo? zone, NodeWriteContext ctx, string property)
    {
        if (date is not { } d) return null;
        switch (d.Kind)
        {
            case SchemaDateKind.Date:
                return d.DateOnlyValue.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            case SchemaDateKind.Offset:
                return d.OffsetValue.ToString(WithOffset, CultureInfo.InvariantCulture);
            default:
                var dt = d.DateTimeValue;
                if (dt.Kind == DateTimeKind.Utc) return dt.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
                if (zone is null)
                {
                    ctx.Warn(Diagnostics.MissingRecommended,
                        $"{DiagnosticText.Safe(property)} is a DateTime without a time zone; written without a UTC offset. Set a TimeZone or use DateTimeOffset.");
                    return dt.ToString(NoOffset, CultureInfo.InvariantCulture);
                }

                var wall = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
                var offset = zone.GetUtcOffset(wall);
                return new DateTimeOffset(wall, offset).ToString(WithOffset, CultureInfo.InvariantCulture);
        }
    }
}
