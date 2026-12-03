namespace Bevel.SocialCards.Internal;

internal static class SocialCardDir
{
    /// <summary>Normalizes to <c>auto</c>, <c>ltr</c> or <c>rtl</c> (case-insensitive); anything else, including null, is <c>auto</c>.</summary>
    public static string Normalize(string? dir) => dir?.Trim().ToLowerInvariant() switch
    {
        "ltr" => "ltr",
        "rtl" => "rtl",
        _ => "auto",
    };
}
