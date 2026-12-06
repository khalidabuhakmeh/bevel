using Microsoft.Extensions.Logging;

namespace Bevel.Images.Internal;

/// <summary>Diagnostic codes BEVEL130–BEVEL136, message formatting and log events.</summary>
internal static class Diagnostics
{
    /// <summary>Invalid Bevel.Images options (error).</summary>
    public const string InvalidOptions = "BEVEL130";

    /// <summary>An image source cannot be resolved to a served physical file (error in export, warning in dev).</summary>
    public const string SourceUnresolved = "BEVEL131";

    /// <summary>A source exceeds MaxSourcePixels and passes through (warning).</summary>
    public const string SourceTooLarge = "BEVEL132";

    /// <summary>Decode or encode failure; the original is kept (warning).</summary>
    public const string EncodeFailed = "BEVEL133";

    /// <summary>The same variant path is recorded with two different cache keys (error).</summary>
    public const string VariantConflict = "BEVEL134";

    /// <summary>A variant output path collides with a route or asset (error; raised by the export contributor).</summary>
    public const string VariantPathCollision = "BEVEL135";

    /// <summary>A <c>data-bevel-image</c> marker is malformed: no <c>src</c>, bad <c>data-bevel-widths</c> or <c>data-bevel-theme</c>, or a dark image without a site-local <c>src</c>. The tag is kept as authored (warning).</summary>
    public const string MalformedMarker = "BEVEL136";

    public static EventId EventFor(string code) => new(int.Parse(code.AsSpan(5), System.Globalization.CultureInfo.InvariantCulture), code);

    public static string HelpUrl(string code) =>
        $"https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/{code.ToLowerInvariant()}/";

    public static string Format(string code, string message) => FormatAs("error", code, message);

    /// <summary><c>severity CODE: message Help: url</c>, the MSBuild-friendly shape used by the other packages.</summary>
    public static string FormatAs(string severity, string code, string message) => $"{severity} {code}: {message} Help: {HelpUrl(code)}";
}

/// <summary>A Bevel.Images error with a diagnostic code; the message carries the code and help link.</summary>
internal sealed class ImageDiagnosticException : InvalidOperationException
{
    public ImageDiagnosticException(string code, string message) : base(Diagnostics.Format(code, message))
    {
        Code = code;
        Detail = message;
    }

    /// <summary>For a message already produced by <see cref="Diagnostics.Format" />.</summary>
    public ImageDiagnosticException(string code, string formattedMessage, bool formatted) : base(formattedMessage)
    {
        Code = code;
        Detail = formattedMessage;
    }

    /// <summary>With the originating exception (for example core's collision exception) as the inner exception.</summary>
    public ImageDiagnosticException(string code, string message, Exception innerException)
        : base(Diagnostics.Format(code, message), innerException)
    {
        Code = code;
        Detail = message;
    }

    public string Code { get; }

    /// <summary>The message without the severity, code and help-link wrapping.</summary>
    public string Detail { get; }
}
