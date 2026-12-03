namespace Bevel.SocialCards.Internal;

/// <summary>Pure per-member merge of <see cref="SocialCardLayout"/> levels. The full precedence resolver is Task 8.</summary>
internal static class SocialCardLayoutMerge
{
    /// <summary>
    ///     Merges <paramref name="levels"/> (highest precedence first; <c>null</c> entries skipped) per member and falls back to
    ///     <see cref="SocialCardLayout.BuiltIn"/>.
    /// </summary>
    public static ResolvedSocialCardLayout Resolve(params SocialCardLayout?[] levels)
    {
        var b = SocialCardLayout.BuiltIn;
        T Pick<T>(Func<SocialCardLayout, T?> get, T builtIn) where T : struct
        {
            foreach (var l in levels)
            {
                if (l is not null && get(l) is { } v) return v;
            }

            return builtIn;
        }

        return new ResolvedSocialCardLayout(
            Pick(l => l.LogoPosition, b.LogoPosition!.Value),
            Pick(l => l.ShowFooter, b.ShowFooter!.Value),
            Pick(l => l.ShowTags, b.ShowTags!.Value),
            Pick(l => l.ShowDate, b.ShowDate!.Value),
            Pick(l => l.TitleMaxLines, b.TitleMaxLines!.Value),
            Pick(l => l.DescriptionMaxLines, b.DescriptionMaxLines!.Value));
    }
}
