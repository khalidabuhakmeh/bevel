using System.Collections.Concurrent;
using System.Text;
using Meziantou.Framework.WebPlatform;
using Meziantou.Framework.WebPlatform.Dom;

namespace Bevel.SocialCards.Internal;

/// <summary>
/// Per-render document loader: serves the HTML document and same-origin <c>/_card/**</c> assets only.
/// Everything else (network, other hosts) is a 404 plus a recorded miss. Never performs I/O to the network.
/// </summary>
internal sealed class RecordingDocumentLoader : DocumentLoader
{
    public const string Origin = "https://card.local";
    public const string DocumentUrl = Origin + "/";
    public const string AssetRoot = "/_card/";

    private readonly byte[] _html;
    private readonly ISocialCardAssetSource _assets;
    private readonly ConcurrentQueue<SocialCardServedAsset> _served = new();

    public RecordingDocumentLoader(string html, ISocialCardAssetSource assets)
    {
        _html = Encoding.UTF8.GetBytes(html);
        _assets = assets;
    }

    /// <summary>Served assets (hit with hash, or miss with null hash), excluding the document itself.</summary>
    public IReadOnlyList<SocialCardServedAsset> Served => [.. _served];

    public override async ValueTask<DocumentResource?> LoadAsync(DocumentRequest request, CancellationToken cancellationToken)
    {
        var url = request.Url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return Miss(url);

        if (string.Equals(uri.GetLeftPart(UriPartial.Authority), Origin, StringComparison.OrdinalIgnoreCase))
        {
            var path = uri.AbsolutePath;
            if (path == "/")
            {
                return new DocumentResource(_html)
                {
                    Headers = [new KeyValuePair<string, string>("Content-Type", "text/html; charset=utf-8")],
                };
            }

            if (path.StartsWith(AssetRoot, StringComparison.Ordinal))
            {
                var asset = await _assets.TryGetAsync(path, cancellationToken).ConfigureAwait(false);
                if (asset is not null)
                {
                    _served.Enqueue(new SocialCardServedAsset(path, asset.Sha256));
                    return new DocumentResource(asset.Bytes)
                    {
                        Headers = [new KeyValuePair<string, string>("Content-Type", asset.ContentType)],
                    };
                }

                _served.Enqueue(new SocialCardServedAsset(path, null));
                return new DocumentResource("") { StatusCode = 404 };
            }
        }

        return Miss(url);
    }

    private DocumentResource Miss(string url)
    {
        _served.Enqueue(new SocialCardServedAsset(url, null));
        return new DocumentResource("") { StatusCode = 404 };
    }
}
