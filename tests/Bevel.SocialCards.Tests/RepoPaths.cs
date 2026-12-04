namespace Bevel.SocialCards.Tests;

/// <summary>Locates the repo root by walking up from the test binaries (robust under ContinuousIntegrationBuild path maps).</summary>
internal static class RepoPaths
{
    public static string Root { get; } = Find();

    /// <summary>Repo-relative directory of the SocialCards golden PNGs.</summary>
    public const string GoldensDirectory = "tests/Bevel.SocialCards.Tests/Goldens";

    public static string Combine(params string[] parts) => Path.Combine([Root, .. parts]);

    private static string Find()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "Bevel.slnx"))) return d.FullName;
        throw new InvalidOperationException("Bevel.slnx not found above " + AppContext.BaseDirectory + "; tests need the repository checkout.");
    }
}

/// <summary>Opt-in sample PNG output: set SOCIALCARD_SAMPLES_DIR to write; otherwise nothing is written and nothing fails.</summary>
internal static class SampleOutput
{
    public const string EnvVar = "SOCIALCARD_SAMPLES_DIR";

    public static void Write(string group, string fileName, byte[] bytes)
    {
        var root = Environment.GetEnvironmentVariable(EnvVar);
        if (string.IsNullOrWhiteSpace(root)) return;
        try
        {
            var dir = Path.Combine(root, group);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, fileName), bytes);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* samples are best-effort */ }
    }
}
