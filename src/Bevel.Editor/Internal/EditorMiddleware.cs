using System.IO.Pipelines;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel.Editor.Internal;

/// <summary>
///     Local-only middleware for <c>Bevel.Editor</c>. Runs only in <c>Development</c> and never during export.
///     Strictly enforces loopback peer (ignoring <see cref="BevelDevToolsOptions.AllowRemote" />), allowed local
///     <c>Host</c>, required <c>X-Bevel-DevTools: 1</c> header, and same-origin checks on writes.
/// </summary>
internal sealed class EditorMiddleware(
    RequestDelegate next,
    IOptions<BevelOptions> bevelOptions,
    IOptions<BevelEditorOptions> editorOptions,
    IDevToolsPeer peer,
    BevelExportRequestProvider export,
    EditorFileService files)
{
    private const int MaxBuffer = ToolbarInjectionMiddleware.MaxBuffer;
    private readonly string _editorPath = bevelOptions.Value.DevTools.Path + "-editor";
    private readonly string _devPath = bevelOptions.Value.DevTools.Path;
    private readonly string _bevelBase = bevelOptions.Value.PathBase;

    public Task InvokeAsync(HttpContext context)
    {
        if (export.Request.Enabled || !editorOptions.Value.Enabled || !bevelOptions.Value.DevTools.Enabled)
            return next(context);

        if (DevToolsPaths.Resolve(context.Request, _bevelBase, _editorPath) is var (_, rest))
            return HandleEditorRequestAsync(context, rest);

        if (!ShouldEnableForPage(context))
            return next(context);

        return HandlePageAsync(context);
    }

    private bool IsLoopbackAndLocalHost(HttpContext context)
    {
        // Strictly loopback-only: intentionally ignores DevToolsOptions.AllowRemote because this endpoint writes files.
        return DevToolsGate.IsPeerAllowed(peer.GetRemoteAddress(context), allowRemote: false) &&
               DevToolsGate.IsHostAllowed(context.Request.Host, extraHosts: null);
    }

    private bool ShouldEnableForPage(HttpContext context)
    {
        if (!bevelOptions.Value.DevTools.Toolbar) return false;
        if (!HttpMethods.IsGet(context.Request.Method)) return false;
        if (context.Request.Headers.ContainsKey("Range")) return false;
        if (!IsLoopbackAndLocalHost(context)) return false;
        if (DevToolsPaths.Resolve(context.Request, _bevelBase, _devPath) is not null) return false;
        return true;
    }

    private async Task HandleEditorRequestAsync(HttpContext context, string rest)
    {
        var response = context.Response;
        if (!IsLoopbackAndLocalHost(context))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        DevToolsGate.ApplySecurityHeaders(response, page: false);

        if (rest.StartsWith("/assets/", StringComparison.Ordinal))
        {
            var isGet = HttpMethods.IsGet(context.Request.Method);
            var isHead = HttpMethods.IsHead(context.Request.Method);
            if (!isGet && !isHead)
            {
                response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                response.Headers.Allow = "GET, HEAD";
                return;
            }

            if (!await EditorAssets.TryServeAsync(context, rest["/assets/".Length..], isHead))
                response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        // API endpoints require the custom header (blocks simple cross-origin requests; no CORS preflight is approved).
        if (context.Request.Headers["X-Bevel-DevTools"] != "1")
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var route = rest.Length > 1 ? rest.TrimEnd('/') : rest;
        if (route.Equals("/v1/ping", StringComparison.OrdinalIgnoreCase))
        {
            if (!HttpMethods.IsGet(context.Request.Method))
            {
                response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                response.Headers.Allow = "GET";
                return;
            }

            await WriteJsonAsync(context, StatusCodes.Status200OK, new EditorPingResponse(files.BootId, files.IsWatching));
            return;
        }

        if (route.Equals("/v1/file", StringComparison.OrdinalIgnoreCase))
        {
            if (HttpMethods.IsGet(context.Request.Method))
            {
                var path = context.Request.Query["path"].FirstOrDefault();
                int? line = int.TryParse(context.Request.Query["line"].FirstOrDefault(), out var l) && l > 0 ? l : null;
                var result = await files.ReadAsync(path, line, context.RequestAborted);
                if (result.Error is not null)
                    await WriteJsonAsync(context, result.Error.StatusCode, new EditorErrorResponse(result.Error.Code, result.Error.Message));
                else
                    await WriteJsonAsync(context, StatusCodes.Status200OK, result.Response!);
                return;
            }

            if (HttpMethods.IsPut(context.Request.Method))
            {
                if (!IsSameOriginRequest(context.Request))
                {
                    await WriteJsonAsync(context, StatusCodes.Status403Forbidden,
                        new EditorErrorResponse("origin_mismatch", "Write requests must originate from the same local origin."));
                    return;
                }

                var maxBody = Math.Max(4096, editorOptions.Value.MaxFileSizeBytes + 64 * 1024);
                if (context.Request.ContentLength is { } len && len > maxBody)
                {
                    await WriteJsonAsync(context, StatusCodes.Status413PayloadTooLarge,
                        new EditorErrorResponse("payload_too_large", "Request body exceeds the editor size limit."));
                    return;
                }

                EditorFileWriteRequest? payload;
                try
                {
                    using var limited = new LimitedReadStream(context.Request.Body, maxBody);
                    payload = await JsonSerializer.DeserializeAsync<EditorFileWriteRequest>(
                        limited, EditorJson.Options, context.RequestAborted);
                }
                catch (PayloadTooLargeException)
                {
                    await WriteJsonAsync(context, StatusCodes.Status413PayloadTooLarge,
                        new EditorErrorResponse("payload_too_large", "Request body exceeds the editor size limit."));
                    return;
                }
                catch (JsonException)
                {
                    await WriteJsonAsync(context, StatusCodes.Status400BadRequest,
                        new EditorErrorResponse("invalid_json", "Request body must be valid JSON."));
                    return;
                }

                if (payload is null)
                {
                    await WriteJsonAsync(context, StatusCodes.Status400BadRequest,
                        new EditorErrorResponse("invalid_json", "Request body is required."));
                    return;
                }

                var write = await files.WriteAsync(payload, context.RequestAborted);
                if (write.Error is not null)
                    await WriteJsonAsync(context, write.Error.StatusCode, new EditorErrorResponse(write.Error.Code, write.Error.Message));
                else if (write.ConflictError is not null)
                    await WriteJsonAsync(context, StatusCodes.Status409Conflict, write.ConflictError);
                else if (write.ValidationError is not null)
                    await WriteJsonAsync(context, StatusCodes.Status422UnprocessableEntity, write.ValidationError);
                else
                    await WriteJsonAsync(context, StatusCodes.Status200OK, write.Response!);
                return;
            }

            response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            response.Headers.Allow = "GET, PUT";
            return;
        }

        response.StatusCode = StatusCodes.Status404NotFound;
    }

    private static bool IsSameOriginRequest(HttpRequest request)
    {
        var fetchSite = request.Headers["Sec-Fetch-Site"].FirstOrDefault();
        if (!string.IsNullOrEmpty(fetchSite) &&
            !fetchSite.Equals("same-origin", StringComparison.OrdinalIgnoreCase) &&
            !fetchSite.Equals("none", StringComparison.OrdinalIgnoreCase))
            return false;

        var origin = request.Headers.Origin.FirstOrDefault();
        if (string.IsNullOrEmpty(origin)) return true; // non-browser local clients (e.g. curl/tests) with X-Bevel-DevTools
        var expected = $"{request.Scheme}://{request.Host}";
        return string.Equals(origin.TrimEnd('/'), expected.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    private async Task HandlePageAsync(HttpContext context)
    {
        var collector = context.RequestServices.GetService<EditorRegionCollector>();
        collector?.Enable();

        var original = context.Features.Get<IHttpResponseBodyFeature>()!;
        var feature = new InjectingBodyFeature(context, original);
        context.Features.Set<IHttpResponseBodyFeature>(feature);
        try
        {
            await next(context);
            await feature.CompleteInjectionAsync(ctx => BuildInjection(ctx, collector));
        }
        finally
        {
            context.Features.Set(original);
        }
    }

    private byte[] BuildInjection(HttpContext context, EditorRegionCollector? collector)
    {
        var editorBase = WebUtility.HtmlEncode(DevToolsPaths.BaseFor(context.Request, _bevelBase, _editorPath));
        var nonce = context.Items["csp-nonce"] as string;
        var nonceAttr = string.IsNullOrEmpty(nonce) ? "" : $" nonce=\"{WebUtility.HtmlEncode(nonce)}\"";
        var manifestJson = JsonSerializer.Serialize(
            new EditorPageManifestDto(collector?.Regions ?? []),
            EditorJson.Options);
        var html =
            $"<script type=\"application/json\" id=\"__bevel-editor-regions\"{nonceAttr}>{manifestJson}</script>" +
            $"<script type=\"module\" src=\"{editorBase}/assets/editor.js\" data-bevel-editor data-api=\"{editorBase}/v1\"{nonceAttr}></script>";
        return Encoding.UTF8.GetBytes(html);
    }

    private static async Task WriteJsonAsync<T>(HttpContext context, int status, T body)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(body, EditorJson.Options);
        var response = context.Response;
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength = bytes.Length;
        await response.Body.WriteAsync(bytes, context.RequestAborted);
    }

    private sealed class PayloadTooLargeException : Exception;

    private sealed class LimitedReadStream(Stream inner, long maxBytes) : Stream
    {
        private long _read;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = inner.Read(buffer, offset, count);
            _read += n;
            if (_read > maxBytes) throw new PayloadTooLargeException();
            return n;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var n = await inner.ReadAsync(buffer, cancellationToken);
            _read += n;
            if (_read > maxBytes) throw new PayloadTooLargeException();
            return n;
        }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class InjectingBodyFeature : IHttpResponseBodyFeature
    {
        private readonly HttpContext _context;
        private readonly IHttpResponseBodyFeature _inner;
        private readonly BufferingStream _stream;
        private PipeWriter? _writer;

        public InjectingBodyFeature(HttpContext context, IHttpResponseBodyFeature inner)
        {
            _context = context;
            _inner = inner;
            _stream = new BufferingStream(this);
        }

        public Stream Stream => _stream;
        public PipeWriter Writer => _writer ??= PipeWriter.Create(_stream, new StreamPipeWriterOptions(leaveOpen: true));

        internal bool? Buffering { get; private set; }
        internal MemoryStream Buffer { get; } = new();
        internal Stream InnerBody => _inner.Stream;

        internal void Decide()
        {
            if (Buffering is not null) return;
            var r = _context.Response;
            Buffering = r.StatusCode is 200 or 404 &&
                        r.Headers.ContentEncoding.Count == 0 &&
                        !r.Headers.ContainsKey("Content-Range") &&
                        r.ContentType is { } ct &&
                        ct.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) &&
                        !ct.Contains("utf-16", StringComparison.OrdinalIgnoreCase) &&
                        !ct.Contains("utf-32", StringComparison.OrdinalIgnoreCase) &&
                        r.ContentLength is not > MaxBuffer;
        }

        public void DisableBuffering() => _inner.DisableBuffering();

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            Decide();
            return Buffering == true ? Task.CompletedTask : _inner.StartAsync(cancellationToken);
        }

        public async Task SendFileAsync(string path, long offset, long? count, CancellationToken cancellationToken = default)
        {
            await FlushBufferedAsync(cancellationToken);
            await _inner.SendFileAsync(path, offset, count, cancellationToken);
        }

        public async Task CompleteAsync()
        {
            if (Buffering == true) return;
            if (_writer is not null) await _writer.FlushAsync();
            await _inner.CompleteAsync();
        }

        internal async Task FlushBufferedAsync(CancellationToken ct)
        {
            Decide();
            if (Buffering != true) return;
            Buffering = false;
            if (Buffer.Length > 0)
            {
                await _inner.Stream.WriteAsync(Buffer.GetBuffer().AsMemory(0, (int)Buffer.Length), ct);
                Buffer.SetLength(0);
            }
        }

        public async Task CompleteInjectionAsync(Func<HttpContext, byte[]> tag)
        {
            if (_writer is not null) await _writer.FlushAsync();
            if (Buffering == true)
            {
                var html = ToolbarInjectionMiddleware.Insert(Buffer.GetBuffer().AsSpan(0, (int)Buffer.Length), tag(_context));
                _context.Response.ContentLength = html.Length;
                await _inner.Stream.WriteAsync(html, _context.RequestAborted);
                Buffering = false;
            }
        }
    }

    private sealed class BufferingStream(InjectingBodyFeature owner) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { if (owner.Buffering == false) owner.InnerBody.Flush(); }
        public override Task FlushAsync(CancellationToken cancellationToken) =>
            owner.Buffering == true ? Task.CompletedTask : owner.InnerBody.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer) => WriteAsync(buffer.ToArray(), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            owner.Decide();
            if (owner.Buffering == true)
            {
                if (owner.Buffer.Length + buffer.Length <= MaxBuffer)
                {
                    owner.Buffer.Write(buffer.Span);
                    return;
                }

                await owner.FlushBufferedAsync(cancellationToken);
            }

            await owner.InnerBody.WriteAsync(buffer, cancellationToken);
        }
    }
}
