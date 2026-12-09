using System.Globalization;
using System.Xml;

namespace Bevel.Feeds.Internal;

internal static class RssWriter
{
    private const string AtomNs = "http://www.w3.org/2005/Atom";
    private const string ContentNs = "http://purl.org/rss/1.0/modules/content/";

    public static string Write(ResolvedFeed feed)
    {
        return XmlOutput.Write(w =>
        {
            w.WriteStartElement("rss");
            w.WriteAttributeString("version", "2.0");
            w.WriteAttributeString("xmlns", "atom", null, AtomNs);
            w.WriteAttributeString("xmlns", "content", null, ContentNs);
            w.WriteStartElement("channel");
            w.Element("title", feed.Title);
            w.Element("link", feed.Link);
            w.Element("description", feed.Description);
            w.WriteStartElement("link", AtomNs);
            w.WriteAttributeString("href", XmlOutput.Clean(feed.SelfUrl));
            w.WriteAttributeString("rel", "self");
            w.WriteAttributeString("type", "application/rss+xml");
            w.WriteEndElement();
            w.Element("language", feed.Language);
            if (feed.Authors.FirstOrDefault(static a => IsEmail(a.Email)) is { } editor)
                w.Element("managingEditor", Mailbox(editor));
            if (feed.Updated is { } updated) w.Element("lastBuildDate", FeedDates.Rfc822(updated));
            if (feed.ImageUrl is { } image)
            {
                w.WriteStartElement("image");
                w.Element("url", image);
                w.Element("title", feed.Title);
                w.Element("link", feed.Link);
                w.WriteEndElement();
            }

            foreach (var item in feed.Items) WriteItem(w, item);
            w.WriteEndElement();
            w.WriteEndElement();
        });
    }

    private static void WriteItem(XmlWriter w, ResolvedItem item)
    {
        w.WriteStartElement("item");
        w.Element("title", item.Title);
        w.Element("link", item.Url);
        w.WriteStartElement("guid");
        w.WriteAttributeString("isPermaLink", item.IdIsUrl ? "true" : "false");
        w.WriteString(XmlOutput.Clean(item.Id));
        w.WriteEndElement();
        if (item.Published is { } published) w.Element("pubDate", FeedDates.Rfc822(published));
        w.Element("description", item.Summary ?? item.ContentHtml);
        w.Element("encoded", item.ContentHtml, ContentNs);
        foreach (var category in item.Categories) w.Element("category", category);
        if (item.Authors.FirstOrDefault(static a => IsEmail(a.Email)) is { } author)
            w.Element("author", Mailbox(author));
        if (item.Enclosure is { } e)
        {
            w.WriteStartElement("enclosure");
            w.WriteAttributeString("url", XmlOutput.Clean(e.Url));
            w.WriteAttributeString("length", e.Length.ToString(CultureInfo.InvariantCulture));
            w.WriteAttributeString("type", XmlOutput.Clean(e.MediaType));
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>True when the value is a plain <c>local@domain</c> address (no display name, no surrounding text).</summary>
    internal static bool IsEmail(string? value)
    {
        return value is not null
               && System.Net.Mail.MailAddress.TryCreate(value, out var mail)
               && mail.Address == value.Trim()
               && string.IsNullOrEmpty(mail.DisplayName);
    }

    private static string Mailbox(ResolvedAuthor a)
    {
        return $"{a.Email} ({a.Name})";
    }
}
