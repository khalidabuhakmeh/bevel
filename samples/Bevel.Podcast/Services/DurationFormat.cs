namespace Bevel.Podcast.Services;

/// <summary>Formats episode durations as rounded minutes or clock timestamps.</summary>
public static class DurationFormat
{
    public static string Minutes(int seconds) => $"{Math.Max(1, (int)Math.Round(seconds / 60.0))} min";

    public static string Clock(int seconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return ts.Hours > 0 ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
    }
}
