namespace Bevel.Docs.Data;

/// <summary>Picks the sponsor card message for a page. Pure, so it can be unit tested.</summary>
public static class SponsorResolver
{
    /// <summary>
    ///     1. Front matter <c>sponsor</c>: <c>none</c> or <c>false</c> hides the card, a known id picks that message.
    ///     2. Otherwise (or for an unknown id) the message whose <see cref="SponsorMessage.Match" /> is the longest prefix of <paramref name="url" />.
    ///     3. Otherwise the default message (empty <see cref="SponsorMessage.Match" />). Returns null when nothing applies.
    /// </summary>
    public static SponsorMessage? Resolve(IReadOnlyList<SponsorMessage> messages, string? sponsor, string url)
    {
        var key = sponsor?.Trim();
        if (key is not null && (key.Equals("none", StringComparison.OrdinalIgnoreCase) || key.Equals("false", StringComparison.OrdinalIgnoreCase)))
            return null;
        if (!string.IsNullOrEmpty(key) && messages.FirstOrDefault(m => m.Id.Equals(key, StringComparison.OrdinalIgnoreCase)) is { } byId)
            return byId;

        SponsorMessage? best = null;
        var bestLength = 0;
        foreach (var m in messages)
        foreach (var prefix in m.Match ?? [])
            if (prefix.Length > bestLength && url.StartsWith(prefix, StringComparison.Ordinal))
            {
                best = m;
                bestLength = prefix.Length;
            }

        return best ?? messages.FirstOrDefault(static m => m.Match is not { Count: > 0 });
    }
}
