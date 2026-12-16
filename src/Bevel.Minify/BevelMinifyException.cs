using Bevel.Minify.Internal;

namespace Bevel.Minify;

/// <summary>Thrown when minification fails under <see cref="BevelMinifyErrorPolicy.Fail" />, or a mapping is invalid.</summary>
public sealed class BevelMinifyException : InvalidOperationException
{
    /// <summary>Creates an exception whose message carries the code and the help link.</summary>
    /// <param name="code">The diagnostic code, for example <c>BEVEL143</c>.</param>
    /// <param name="message">The detail message.</param>
    public BevelMinifyException(string code, string message)
        : base(Diagnostics.Format("error", code, message))
    {
        Code = code;
    }

    /// <summary>The diagnostic code, for example <c>BEVEL143</c>.</summary>
    public string Code { get; }
}
