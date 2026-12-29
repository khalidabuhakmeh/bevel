using Bevel.Markdown;

namespace Bevel.Announcement.Data;

public sealed class ValidateStory(IHostEnvironment env) : IProcessor<StoryChapter>
{
    public ProcessResult<StoryChapter> Process(StoryChapter s)
    {
        var disk = Path.Combine(env.ContentRootPath, "wwwroot", s.Photo.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(disk))
            throw new InvalidOperationException($"Story '{s.Slug}': missing photo '{disk}'.");
        return s;
    }
}

[DataSource("Stories", "./*.md", OrderBy = "Order asc")]
[Process<ValidateStory>]
public sealed record StoryChapter(
    [Unique(IgnoreCase = true)] string Slug,
    int Order,
    string Title,
    string Photo,
    string PhotoCaption,
    string Summary,
    string RawMarkdown,
    [Process<ExcerptProcessor>(nameof(RawMarkdown))] string Excerpt = "");
