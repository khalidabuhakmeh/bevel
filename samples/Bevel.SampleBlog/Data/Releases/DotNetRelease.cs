namespace Bevel.SampleBlog.Data;

public enum ReleaseType
{
    Lts,
    Sts
}

public enum SupportPhase
{
    Active,
    Eol
}

/// <summary>One .NET release line. Derived from dotnet/core release metadata (MIT).</summary>
public sealed record DotNetRelease(
    string Version,
    string Product,
    ReleaseType ReleaseType,
    DateOnly Released,
    DateOnly EndOfSupport,
    SupportPhase SupportPhase,
    string LatestPatch,
    string LatestSdk,
    int PatchReleases)
{
    /// <summary>Taken from the recorded support phase, never from the clock (see <see cref="DotNetReleasesLoader" />).</summary>
    public bool IsSupported => SupportPhase == SupportPhase.Active;
}
