using System.Text;
using System.Xml;

namespace Bevel.Feeds.Internal;

internal static class XmlOutput
{
    /// <summary>Writes a document with a UTF-8 (no BOM) declaration, two-space indent and <c>\n</c> newlines.</summary>
    public static string Write(Action<XmlWriter> body)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            IndentChars = "  ",
            NewLineChars = "\n",
            NewLineHandling = NewLineHandling.Replace,
            OmitXmlDeclaration = false
        };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            writer.WriteStartDocument();
            body(writer);
            writer.WriteEndDocument();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Removes characters that are not legal in XML 1.0 (such as <c>\u0001</c>).</summary>
    public static string Clean(string value)
    {
        StringBuilder? sb = null;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            var pair = char.IsHighSurrogate(c) && i + 1 < value.Length && XmlConvert.IsXmlSurrogatePair(value[i + 1], c);
            if (pair)
            {
                sb?.Append(c).Append(value[i + 1]);
                i++;
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                sb?.Append(c);
            }
            else
            {
                sb ??= new StringBuilder(value, 0, i, value.Length);
            }
        }

        return sb?.ToString() ?? value;
    }

    public static void Element(this XmlWriter w, string name, string? value, string? ns = null)
    {
        if (value is null) return;
        w.WriteElementString(name, ns, Clean(value));
    }
}
