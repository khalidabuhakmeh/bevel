namespace Bevel.Minify;

/// <summary>What to do when NUglify reports an error for a piece of content.</summary>
public enum BevelMinifyErrorPolicy
{
    /// <summary>Log a warning and keep the original, unminified content.</summary>
    Warn = 0,

    /// <summary>Throw a <see cref="BevelMinifyException" />, failing the request or export.</summary>
    Fail = 1
}
