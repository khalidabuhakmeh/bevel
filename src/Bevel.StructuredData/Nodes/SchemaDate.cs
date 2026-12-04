namespace Bevel.StructuredData;

internal enum SchemaDateKind { Date, Offset, DateTime }

/// <summary>
///     A date or date-time for a node property. Implicitly converts from <see cref="DateOnly"/> (written <c>yyyy-MM-dd</c>),
///     <see cref="DateTimeOffset"/> (ISO 8601 with offset) and <see cref="DateTime"/> (UTC → <c>Z</c>; otherwise needs a time zone).
/// </summary>
public readonly struct SchemaDate
{
    internal SchemaDateKind Kind { get; }
    internal DateOnly DateOnlyValue { get; }
    internal DateTimeOffset OffsetValue { get; }
    internal DateTime DateTimeValue { get; }

    private SchemaDate(SchemaDateKind kind, DateOnly d, DateTimeOffset o, DateTime t)
    {
        Kind = kind; DateOnlyValue = d; OffsetValue = o; DateTimeValue = t;
    }

    /// <summary>From a date-only value.</summary>
    public static implicit operator SchemaDate(DateOnly value) => new(SchemaDateKind.Date, value, default, default);

    /// <summary>From a value with an offset.</summary>
    public static implicit operator SchemaDate(DateTimeOffset value) => new(SchemaDateKind.Offset, default, value, default);

    /// <summary>From a <see cref="DateTime"/>; UTC kind is written with <c>Z</c>, other kinds need a time zone.</summary>
    public static implicit operator SchemaDate(DateTime value) => new(SchemaDateKind.DateTime, default, default, value);
}
