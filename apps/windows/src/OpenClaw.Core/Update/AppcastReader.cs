using System.Globalization;
using System.Xml.Linq;

namespace OpenClaw.Core.Update;

/// <summary>
/// Parses a Sparkle-format <c>appcast.xml</c> document. Follows the same
/// RSS 2.0 + <c>xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle"</c>
/// layout that <c>apps/macos</c> consumes so the Windows tray can read
/// the same feed as the macOS Sparkle updater.
/// </summary>
public static class AppcastReader
{
    private static readonly XNamespace SparkleNs = "http://www.andymatuschak.org/xml-namespaces/sparkle";

    /// <summary>
    /// Parse an appcast from a raw XML string. Throws
    /// <see cref="AppcastFormatException"/> when the root element is
    /// missing or malformed.
    /// </summary>
    public static Appcast Parse(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            throw new AppcastFormatException("Appcast XML is empty");
        }

        XDocument doc;
        try
        {
            doc = XDocument.Parse(xml);
        }
        catch (System.Xml.XmlException ex)
        {
            throw new AppcastFormatException($"Appcast XML is malformed: {ex.Message}", ex);
        }

        var rss = doc.Root;
        if (rss is null || !string.Equals(rss.Name.LocalName, "rss", StringComparison.OrdinalIgnoreCase))
        {
            throw new AppcastFormatException($"Expected <rss> root element, got <{rss?.Name.LocalName ?? "null"}>");
        }

        var channel = rss.Element("channel");
        if (channel is null)
        {
            throw new AppcastFormatException("Appcast RSS is missing a <channel> element");
        }

        var items = channel.Elements("item").Select(ParseItem).ToList();
        return new Appcast
        {
            Title = channel.Element("title")?.Value,
            Link = channel.Element("link")?.Value,
            Description = channel.Element("description")?.Value,
            Language = channel.Element("language")?.Value,
            Items = items,
        };
    }

    private static AppcastItem ParseItem(XElement item)
    {
        var version = (item.Element(SparkleNs + "version")?.Value
                   ?? item.Element("version")?.Value
                   ?? string.Empty).Trim();

        var shortVersion = (item.Element(SparkleNs + "shortVersionString")?.Value
                        ?? item.Element("shortVersionString")?.Value)?.Trim();

        var channelTag = (item.Element(SparkleNs + "channel")?.Value
                      ?? item.Element("channel")?.Value)?.Trim();

        var title = item.Element("title")?.Value?.Trim();
        var description = item.Element("description")?.Value;
        var releaseNotesUrl = (item.Element(SparkleNs + "releaseNotesLink")?.Value
                           ?? item.Element("releaseNotesLink")?.Value)?.Trim();

        var pubDate = ParsePubDate(item.Element("pubDate")?.Value);
        var minVersion = (item.Element(SparkleNs + "minimumSystemVersion")?.Value
                      ?? item.Element("minimumSystemVersion")?.Value)?.Trim();

        var enclosure = item.Element("enclosure");
        string? downloadUrl = null;
        long? downloadLength = null;
        string? downloadMimeType = null;
        string? sha256 = null;
        string? dsaSig = null;
        string? edSig = null;
        if (enclosure is not null)
        {
            downloadUrl = enclosure.Attribute("url")?.Value;
            if (long.TryParse(
                    enclosure.Attribute("length")?.Value,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var len))
            {
                downloadLength = len;
            }
            downloadMimeType = enclosure.Attribute("type")?.Value;
            sha256 = enclosure.Attribute(SparkleNs + "sha256")?.Value
                  ?? enclosure.Attribute("sha256")?.Value;
            dsaSig = enclosure.Attribute(SparkleNs + "dsaSignature")?.Value;
            edSig = enclosure.Attribute(SparkleNs + "edSignature")?.Value;

            // If no explicit <sparkle:version> on the item, fall back to
            // the version attribute on the enclosure.
            if (string.IsNullOrEmpty(version))
            {
                version = (enclosure.Attribute(SparkleNs + "version")?.Value ?? string.Empty).Trim();
            }
            if (string.IsNullOrEmpty(shortVersion))
            {
                shortVersion = enclosure.Attribute(SparkleNs + "shortVersionString")?.Value?.Trim();
            }
        }

        System.Version? parsedVersion = null;
        if (!string.IsNullOrEmpty(version) && System.Version.TryParse(version, out var v))
        {
            parsedVersion = v;
        }

        return new AppcastItem
        {
            Version = version,
            ParsedVersion = parsedVersion,
            ShortVersion = shortVersion,
            Channel = channelTag,
            Title = title,
            ReleaseNotesHtml = description,
            ReleaseNotesUrl = releaseNotesUrl,
            PublishedAt = pubDate,
            DownloadUrl = downloadUrl,
            DownloadLength = downloadLength,
            DownloadMimeType = downloadMimeType,
            Sha256 = sha256,
            DsaSignature = dsaSig,
            EdSignature = edSig,
            MinimumSystemVersion = minVersion,
            RawXml = item.ToString(),
        };
    }

    private static DateTimeOffset? ParsePubDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        // RFC 822 is the standard RSS pubDate format; the invariant
        // culture parser handles it along with ISO 8601 as a fallback.
        if (DateTimeOffset.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var dto))
        {
            return dto;
        }
        return null;
    }
}

/// <summary>Thrown when appcast XML can't be parsed.</summary>
public sealed class AppcastFormatException : Exception
{
    public AppcastFormatException(string message) : base(message) { }
    public AppcastFormatException(string message, Exception innerException) : base(message, innerException) { }
}
