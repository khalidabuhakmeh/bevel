using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Bevel.Editor.Internal;

/// <summary>
///     Strictly allowlisted, loopback-only local file reader/writer for <c>Bevel.Editor</c>. Enforces provenance
///     allowlist, symlink rejection, SHA-256 ETag optimistic concurrency, pre-save syntax validation, and atomic writes
///     preserving original line endings.
/// </summary>
internal sealed class EditorFileService(
    EditorProvenanceStore provenance,
    IOptions<BevelEditorOptions> options,
    IOptions<BevelOptions>? bevelOptions = null)
{
    public string BootId { get; } = Guid.NewGuid().ToString("N");

    public bool IsWatching =>
        (bevelOptions?.Value.DevTools.LiveReload ?? false) ||
        string.Equals(Environment.GetEnvironmentVariable("DOTNET_WATCH"), "1", StringComparison.Ordinal);

    public async Task<ReadResult> ReadAsync(string? rawPath, int? line, CancellationToken ct)
    {
        if (!TryResolveAllowlistedFile(rawPath, out var relative, out var fullPath, out var error))
            return ReadResult.Fail(error!.StatusCode, error.Code, error.Message);

        var maxBytes = Math.Max(1024, options.Value.MaxFileSizeBytes);
        var info = new FileInfo(fullPath);
        if (!info.Exists)
            return ReadResult.Fail(404, "not_found", $"File '{relative}' no longer exists on disk.");
        if (info.Length > maxBytes)
            return ReadResult.Fail(413, "file_too_large", $"File '{relative}' exceeds the {maxBytes} byte editor limit.");

        var bytes = await File.ReadAllBytesAsync(fullPath, ct);
        if (LooksBinary(bytes))
            return ReadResult.Fail(415, "binary_file", $"File '{relative}' appears to be binary and cannot be edited as text.");

        var etag = ComputeEtag(bytes);
        var content = DecodeUtf8(bytes);
        var normalizedContent = content.Replace("\r\n", "\n");
        var lineCount = BevelSourceLineScanner.CountLines(normalizedContent);
        var ideUri = BuildIdeUri(fullPath, line ?? 1);

        return ReadResult.Ok(new EditorFileReadResponse(
            relative,
            EditorSyntaxValidator.DetectFormat(relative),
            normalizedContent,
            etag,
            lineCount,
            ideUri));
    }

    public async Task<WriteResult> WriteAsync(EditorFileWriteRequest request, CancellationToken ct)
    {
        if (!TryResolveAllowlistedFile(request.Path, out var relative, out var fullPath, out var error))
            return WriteResult.Fail(error!.StatusCode, error.Code, error.Message);

        var maxBytes = Math.Max(1024, options.Value.MaxFileSizeBytes);
        var incomingSize = Encoding.UTF8.GetByteCount(request.Content ?? "");
        if (incomingSize > maxBytes)
            return WriteResult.Fail(413, "file_too_large", $"Content exceeds the {maxBytes} byte editor limit.");

        if (!File.Exists(fullPath))
            return WriteResult.Fail(404, "not_found", $"File '{relative}' does not exist on disk.");

        var existingBytes = await File.ReadAllBytesAsync(fullPath, ct);
        var currentEtag = ComputeEtag(existingBytes);
        if (string.IsNullOrWhiteSpace(request.Etag) ||
            !string.Equals(request.Etag.Trim(), currentEtag, StringComparison.Ordinal))
        {
            var currentText = DecodeUtf8(existingBytes).Replace("\r\n", "\n");
            return WriteResult.Conflict(new EditorConflictResponse(
                "conflict",
                "This file changed on disk since you opened it. Reload the latest version or choose Overwrite.",
                currentEtag,
                currentText));
        }

        var content = request.Content ?? "";
        if (!request.Force)
        {
            var failure = EditorSyntaxValidator.Validate(relative, content);
            if (failure is not null)
                return WriteResult.Invalid(new EditorValidationErrorResponse(
                    "syntax_error",
                    failure.Message,
                    failure.Line,
                    failure.Column));
        }

        // Preserve original line-ending style (CRLF vs LF) and UTF-8 BOM presence if any.
        var hadBom = existingBytes.Length >= 3 &&
                     existingBytes[0] == 0xEF && existingBytes[1] == 0xBB && existingBytes[2] == 0xBF;
        var hadCrLf = DetectCrLf(existingBytes);
        var toWrite = hadCrLf
            ? content.Replace("\r\n", "\n").Replace("\n", "\r\n")
            : content.Replace("\r\n", "\n");

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: hadBom);
        var outBytes = encoding.GetBytes(toWrite);

        // Atomic write in the same directory so dotnet watch observes a single clean replacement.
        var dir = Path.GetDirectoryName(fullPath)!;
        var temp = Path.Combine(dir, $".bevel-edit-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temp, outBytes, ct);
            File.Move(temp, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                try { File.Delete(temp); } catch { /* ignore cleanup errors */ }
        }

        var newEtag = ComputeEtag(outBytes);
        return WriteResult.Ok(new EditorFileWriteResponse(relative, newEtag, IsWatching, BootId));
    }

    private bool TryResolveAllowlistedFile(string? rawPath, out string relative, out string fullPath, out FileError? error)
    {
        relative = "";
        fullPath = "";
        error = null;

        if (!provenance.TryNormalizeSafeRelativePath(rawPath, out relative))
        {
            error = new FileError(400, "invalid_path", "The requested file path is not valid.");
            return false;
        }

        if (!provenance.IsAllowlisted(relative))
        {
            error = new FileError(403, "not_allowlisted", $"File '{relative}' is not a registered editable data source.");
            return false;
        }

        fullPath = Path.GetFullPath(Path.Combine(provenance.ContentRootPath, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (EditorProvenanceStore.HasSymlinkInChain(fullPath, provenance.ContentRootPath))
        {
            error = new FileError(403, "symlink_rejected", "Symbolic links cannot be read or edited.");
            return false;
        }

        return true;
    }

    private string? BuildIdeUri(string fullPath, int line)
    {
        var o = options.Value;
        var template = !string.IsNullOrWhiteSpace(o.IdeUriTemplate)
            ? o.IdeUriTemplate.Trim()
            : o.Ide switch
            {
                EditorIde.VsCode => "vscode://file/{fullPath}:{line}",
                EditorIde.Rider => "jetbrains://rider/navigate/reference?path={fullPath}&line={line}",
                EditorIde.Cursor => "cursor://file/{fullPath}:{line}",
                EditorIde.Zed => "zed://file/{fullPath}:{line}",
                _ => null
            };
        if (string.IsNullOrEmpty(template)) return null;

        // Disallow web/script schemes for IDE links.
        var colon = template.IndexOf(':');
        if (colon <= 0) return null;
        var scheme = template[..colon];
        if (scheme.Equals("http", StringComparison.OrdinalIgnoreCase) ||
            scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
            scheme.Equals("javascript", StringComparison.OrdinalIgnoreCase) ||
            scheme.Equals("data", StringComparison.OrdinalIgnoreCase) ||
            scheme.Equals("vbscript", StringComparison.OrdinalIgnoreCase))
            return null;

        var safePath = Uri.EscapeDataString(fullPath.Replace('\\', '/')).Replace("%2F", "/", StringComparison.OrdinalIgnoreCase);
        var safeLine = Math.Max(1, line).ToString();
        return template.Replace("{fullPath}", safePath, StringComparison.Ordinal)
            .Replace("{line}", safeLine, StringComparison.Ordinal);
    }

    private static string ComputeEtag(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string DecodeUtf8(byte[] bytes)
    {
        var offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
    }

    private static bool DetectCrLf(byte[] bytes)
    {
        for (var i = 0; i < bytes.Length - 1; i++)
            if (bytes[i] == (byte)'\r' && bytes[i + 1] == (byte)'\n')
                return true;
        return false;
    }

    private static bool LooksBinary(byte[] bytes)
    {
        var limit = Math.Min(bytes.Length, 8192);
        for (var i = 0; i < limit; i++)
            if (bytes[i] == 0)
                return true;
        return false;
    }

    internal sealed record FileError(int StatusCode, string Code, string Message);

    internal sealed record ReadResult(EditorFileReadResponse? Response, FileError? Error)
    {
        public static ReadResult Ok(EditorFileReadResponse response) => new(response, null);
        public static ReadResult Fail(int status, string code, string message) => new(null, new FileError(status, code, message));
    }

    internal sealed record WriteResult(
        EditorFileWriteResponse? Response,
        EditorValidationErrorResponse? ValidationError,
        EditorConflictResponse? ConflictError,
        FileError? Error)
    {
        public static WriteResult Ok(EditorFileWriteResponse response) => new(response, null, null, null);
        public static WriteResult Invalid(EditorValidationErrorResponse err) => new(null, err, null, null);
        public static WriteResult Conflict(EditorConflictResponse err) => new(null, null, err, null);
        public static WriteResult Fail(int status, string code, string message) => new(null, null, null, new FileError(status, code, message));
    }
}
