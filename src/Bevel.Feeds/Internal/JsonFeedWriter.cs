using System.Text;
using System.Text.Json;

namespace Bevel.Feeds.Internal;

internal static class JsonFeedWriter
{
    public static string Write(ResolvedFeed feed)
    {
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            w.WriteStartObject();
            w.WriteString("version", "https://jsonfeed.org/version/1.1");
            w.WriteString("title", feed.Title);
            w.WriteString("home_page_url", feed.Link);
            w.WriteString("feed_url", feed.SelfUrl);
            w.WriteString("description", feed.Description);
            Str(w, "icon", feed.ImageUrl);
            Str(w, "language", feed.Language);
            Authors(w, feed.Authors);
            w.WriteStartArray("items");
            foreach (var item in feed.Items) Item(w, item);
            w.WriteEndArray();
            w.WriteEndObject();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()) + "\n";
    }

    private static void Item(Utf8JsonWriter w, ResolvedItem item)
    {
        w.WriteStartObject();
        w.WriteString("id", item.Id);
        w.WriteString("url", item.Url);
        w.WriteString("title", item.Title);
        if (item.ContentHtml is { } html)
        {
            w.WriteString("content_html", html);
            Str(w, "summary", item.Summary);
        }
        else
        {
            w.WriteString("content_text", item.Summary ?? item.Title);
        }

        Str(w, "image", item.ImageUrl);
        if (item.Published is { } p) w.WriteString("date_published", FeedDates.Rfc3339(p));
        if (item.Updated is { } u) w.WriteString("date_modified", FeedDates.Rfc3339(u));
        Authors(w, item.Authors);
        if (item.Categories.Count > 0)
        {
            w.WriteStartArray("tags");
            foreach (var c in item.Categories) w.WriteStringValue(c);
            w.WriteEndArray();
        }

        if (item.Enclosure is { } e)
        {
            w.WriteStartArray("attachments");
            w.WriteStartObject();
            w.WriteString("url", e.Url);
            w.WriteString("mime_type", e.MediaType);
            w.WriteNumber("size_in_bytes", e.Length);
            w.WriteEndObject();
            w.WriteEndArray();
        }

        w.WriteEndObject();
    }

    private static void Authors(Utf8JsonWriter w, IReadOnlyList<ResolvedAuthor> authors)
    {
        if (authors.Count == 0) return;
        w.WriteStartArray("authors");
        foreach (var a in authors)
        {
            w.WriteStartObject();
            w.WriteString("name", a.Name);
            Str(w, "url", a.Url);
            w.WriteEndObject();
        }

        w.WriteEndArray();
    }

    private static void Str(Utf8JsonWriter w, string name, string? value)
    {
        if (value is not null) w.WriteString(name, value);
    }
}
