namespace Bevel.Pagefind;

/// <summary>Thrown for Bevel.Pagefind failures; carries the <c>BEVELnnn</c> diagnostic code.</summary>
public sealed class BevelPagefindException : Exception
{
    /// <summary>The diagnostic code, for example <c>BEVEL114</c>.</summary>
    public string Code { get; }

    /// <summary>Creates the exception; the message is prefixed with the code and suffixed with the help link.</summary>
    public BevelPagefindException(string code, string message, Exception? inner = null)
        : base(Internal.Diagnostics.Format(code, message), inner) => Code = code;
}
