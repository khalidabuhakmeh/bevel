namespace Bevel.Podcast.Data;

/// <summary>Validates episode duration, artwork path, and audio file existence at build time.</summary>
public sealed class ValidateEpisode(IHostEnvironment env) : IProcessor<Episode>
{
    public ProcessResult<Episode> Process(Episode episode)
    {
        if (episode.DurationSeconds <= 0)
            throw new InvalidOperationException($"Episode '{episode.Slug}': durationSeconds must be positive.");
        if (string.IsNullOrWhiteSpace(episode.AudioFile) || !episode.AudioFile.StartsWith('/'))
            throw new InvalidOperationException($"Episode '{episode.Slug}': audioFile must be a root-relative path.");

        var audioDiskPath = Path.Combine(env.ContentRootPath, "wwwroot", episode.AudioFile.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(audioDiskPath))
            throw new InvalidOperationException($"Episode '{episode.Slug}': audio file '{episode.AudioFile}' not found at '{audioDiskPath}'.");

        var artDiskPath = Path.Combine(env.ContentRootPath, "wwwroot", episode.Artwork.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(artDiskPath))
            throw new InvalidOperationException($"Episode '{episode.Slug}': artwork '{episode.Artwork}' not found.");

        return episode;
    }
}
