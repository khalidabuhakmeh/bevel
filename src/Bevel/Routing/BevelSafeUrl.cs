namespace Bevel;

/// <summary>Shared check for redirect targets built from a path base or route.</summary>
internal static class BevelSafeUrl
{
    /// <summary>
    ///     A redirect target is safe only as a single-slash local URL: <c>//host</c> and <c>/\host</c> are read by browsers
    ///     as another origin, and control characters allow header injection. Unsafe targets are not redirected.
    /// </summary>
    internal static bool IsLocal(string location)
    {
        if (location.Length == 0 || location[0] != '/') return false;
        if (location.Length > 1 && (location[1] == '/' || location[1] == '\\')) return false;
        foreach (var c in location)
            if (char.IsControl(c)) return false;
        return true;
    }
}
