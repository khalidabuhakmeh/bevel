namespace Bevel.StructuredData;

/// <summary>Thrown for Bevel.StructuredData failures; carries the <c>BEVELnnn</c> diagnostic code.</summary>
public sealed class BevelStructuredDataException : Exception
{
    /// <summary>The diagnostic code, for example <c>BEVEL118</c>.</summary>
    public string Code { get; }

    /// <summary>Creates the exception; the message is prefixed with the code and suffixed with the help link.</summary>
    public BevelStructuredDataException(string code, string message, Exception? inner = null)
        : base(Internal.Diagnostics.Format(code, message), inner) => Code = code;
}
