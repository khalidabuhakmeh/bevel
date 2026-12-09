using System.Globalization;
using System.Xml;

namespace Bevel.Feeds.Internal;

internal static class AtomWriter
{
    private const string Ns = "http://www.w3.org/2005/Atom";

    public static string Write(ResolvedFeed feed)
    {
        var updated = feed.Updated ?? throw new InvalidOperationException(
            $"Feed '{feed.Route}': Atom requires an updated date. Set BevelFeed.Updated or give at least one item an Updated or Published date.");

        return XmlOutput.Write(w =>
        {
            w.WriteStartElement("feed", Ns);
            w.Element("id", feed.Id, Ns);
            w.Element("title", feed.Title, Ns);
            w.Element("updated", FeedDates.Rfc3339(updated), Ns);
            Link(w, "self", feed.SelfUrl, "application/atom+xml");
            Link(w, "alternate", feed.Link, null);
            var authors = feed.Authors;
            if (authors.Count == 0 && !(feed.Items.Count > 0 && feed.Items.All(static i => i.Authors.Count > 0)))
                authors = [new ResolvedAuthor(feed.Title, null, null)];
            foreach (var a in authors) Author(w, a);
            if (feed.Description != feed.Title) w.Element("subtitle", feed.Description, Ns);
            w.Element("logo", feed.ImageUrl, Ns);
            foreach (var item in feed.Items) Entry(w, item, updated);
            w.WriteEndElement();
        });
    }

    private static void Entry(XmlWriter w, ResolvedItem item, DateTimeOffset feedUpdated)
    {
        w.WriteStartElement("entry", Ns);
        w.Element("id", item.Id, Ns);
        w.Element("title", item.Title, Ns);
        w.Element("updated", FeedDates.Rfc3339(item.Updated ?? item.Published ?? feedUpdated), Ns);
        if (item.Published is { } p) w.Element("published", FeedDates.Rfc3339(p), Ns);
        Link(w, "alternate", item.Url, null);
        if (item.Enclosure is { } e) Link(w, "enclosure", e.Url, e.MediaType, e.Length);
        foreach (var a in item.Authors) Author(w, a);
        foreach (var c in item.Categories)
        {
            w.WriteStartElement("category", Ns);
            w.WriteAttributeString("term", XmlOutput.Clean(c));
            w.WriteEndElement();
        }

        if (item.Summary is { } s)
        {
            w.WriteStartElement("summary", Ns);
            w.WriteAttributeString("type", "text");
            w.WriteString(XmlOutput.Clean(s));
            w.WriteEndElement();
        }

        if (item.ContentHtml is { } html)
        {
            w.WriteStartElement("content", Ns);
            w.WriteAttributeString("type", "html");
            w.WriteString(XmlOutput.Clean(html));
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    private static void Link(XmlWriter w, string rel, string href, string? type, long? length = null)
    {
        w.WriteStartElement("link", Ns);
        w.WriteAttributeString("rel", rel);
        if (type is not null) w.WriteAttributeString("type", XmlOutput.Clean(type));
        w.WriteAttributeString("href", XmlOutput.Clean(href));
        if (length is { } l) w.WriteAttributeString("length", l.ToString(CultureInfo.InvariantCulture));
        w.WriteEndElement();
    }

    private static void Author(XmlWriter w, ResolvedAuthor a)
    {
        w.WriteStartElement("author", Ns);
        w.Element("name", a.Name, Ns);
        w.Element("uri", a.Url, Ns);
        w.Element("email", a.Email, Ns);
        w.WriteEndElement();
    }
}
