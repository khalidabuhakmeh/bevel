namespace Bevel.Images.Internal;

/// <summary>Bounds on caller-supplied widths, so one image can never fan out into an unbounded number of encoded variants.</summary>
internal static class ImageLimits
{
    /// <summary>Most distinct widths one image may request.</summary>
    public const int MaxWidths = 16;

    /// <summary>Largest width (pixels) a caller may request.</summary>
    public const int MaxWidth = 16384;

    /// <summary>Longest <c>data-bevel-widths</c> attribute value.</summary>
    public const int MaxWidthsAttributeLength = 256;

    /// <summary>Checks the (already distinct) widths; <paramref name="why" /> completes the sentence "BevelImage Widths ...".</summary>
    public static bool WidthsAreWithinLimits(IReadOnlyCollection<int> distinctWidths, out string why)
    {
        if (distinctWidths.Count > MaxWidths) { why = $"allows at most {MaxWidths} distinct widths, got {distinctWidths.Count}."; return false; }
        foreach (var w in distinctWidths)
            if (w > MaxWidth) { why = $"must not exceed {MaxWidth}, got {w}."; return false; }
        why = "";
        return true;
    }
}
