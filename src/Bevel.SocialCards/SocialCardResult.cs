namespace Bevel.SocialCards;

/// <summary>A rendered image.</summary>
/// <param name="Png">The PNG bytes.</param>
public sealed record SocialCardResult(ReadOnlyMemory<byte> Png);
