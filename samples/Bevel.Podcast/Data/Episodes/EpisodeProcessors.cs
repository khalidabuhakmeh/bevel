namespace Bevel.Podcast.Data;

/// <summary>Validates episode duration, artwork path, and audio file existence at build time.</summary>
public sealed class ValidateEpisode(IHostEnvironment env) : IProcessor<Episode>
{
    public ProcessResult<Episode> Process(Episode ep)
    {
        if (ep.DurationSeconds <= 0)
            throw new InvalidOperationException($"Episode '{ep.Slug}': durationSeconds must be positive.");
        if (string.IsNullOrWhiteSpace(ep.AudioFile) || !ep.AudioFile.StartsWith('/'))
            throw new InvalidOperationException($"Episode '{ep.Slug}': audioFile must be a root-relative path.");

        var audioDiskPath = Path.Combine(env.ContentRootPath, "wwwroot", ep.AudioFile.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(audioDiskPath))
            throw new InvalidOperationException($"Episode '{ep.Slug}': audio file '{ep.AudioFile}' not found at '{audioDiskPath}'.");

        var artDiskPath = Path.Combine(env.ContentRootPath, "wwwroot", ep.Artwork.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(artDiskPath))
            throw new InvalidOperationException($"Episode '{ep.Slug}': artwork '{ep.Artwork}' not found.");

        return ep;
    }
}
