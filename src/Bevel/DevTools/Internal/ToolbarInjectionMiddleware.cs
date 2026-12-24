using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Options;

namespace Bevel;

/// <summary>
///     Injects the dev tools toolbar script into HTML responses (R9). Runs inside <see cref="DevToolsMiddleware" />, only
///     in Development. It buffers a response only when it can be injected: GET, status 200 or 404, <c>text/html</c>,
///     no <c>Content-Encoding</c>, no <c>Range</c>, and no larger than <see cref="MaxBuffer" />; everything else streams
///     through untouched.
/// </summary>
internal sealed class ToolbarInjectionMiddleware(
    RequestDelegate next,
    IOptions<BevelOptions> options,
    IDevToolsPeer peer,
    BevelExportRequestProvider export)
{
    internal const int MaxBuffer = 8 * 1024 * 1024;
    private static readonly byte[] BodyClose = "</body>"u8.ToArray();

    private readonly string _devPath = options.Value.DevTools.Path;
    private readonly string _bevelBase = options.Value.PathBase;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!ShouldConsider(context))
        {
            await next(context);
            return;
        }

        var original = context.Features.Get<IHttpResponseBodyFeature>()!;
        var feature = new InjectingBodyFeature(context, original);
        context.Features.Set<IHttpResponseBodyFeature>(feature);
        try
        {
            await next(context);
            await feature.CompleteInjectionAsync(Build);
        }
        finally
        {
            context.Features.Set(original);
        }
    }

    private bool ShouldConsider(HttpContext context)
    {
        var o = options.Value.DevTools;
        if (!o.Toolbar || export.Request.Enabled) return false;
        if (!HttpMethods.IsGet(context.Request.Method)) return false;
        if (context.Request.Headers.ContainsKey("Range")) return false;
        if (!DevToolsGate.IsPeerAllowed(peer.GetRemoteAddress(context), o.AllowRemote) ||
            !DevToolsGate.IsHostAllowed(context.Request.Host, o.AllowRemote ? o.AllowedHosts : null)) return false;
        if (DevToolsPaths.Resolve(context.Request, _bevelBase, _devPath) is not null) return false;
        return true;
    }

    private byte[] Build(HttpContext context)
    {
        return Encoding.UTF8.GetBytes(DevToolsScriptTag.Render(DevToolsPaths.BaseFor(context.Request, _bevelBase, _devPath), context.Items["csp-nonce"] as string,
            DevToolsSiteInfo.From(options.Value, context.Request), options.Value.DevTools.LiveReload));
    }

    /// <summary>Inserts <paramref name="tag" /> before the last case-insensitive <c>&lt;/body&gt;</c>, else appends it.</summary>
    internal static byte[] Insert(ReadOnlySpan<byte> html, ReadOnlySpan<byte> tag)
    {
        var at = html.Length;
        for (var i = html.Length - BodyClose.Length; i >= 0; i--)
            if (Matches(html.Slice(i, BodyClose.Length)))
            {
                at = i;
                break;
            }

        var result = new byte[html.Length + tag.Length];
        html[..at].CopyTo(result);
        tag.CopyTo(result.AsSpan(at));
        html[at..].CopyTo(result.AsSpan(at + tag.Length));
        return result;
    }

    private static bool Matches(ReadOnlySpan<byte> s)
    {
        for (var i = 0; i < BodyClose.Length; i++)
        {
            var c = s[i];
            if (c is >= (byte)'A' and <= (byte)'Z') c += 32;
            if (c != BodyClose[i]) return false;
        }

        return true;
    }

    /// <summary>Decides on the first write whether to buffer, then either buffers or passes through.</summary>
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

        // null: undecided, true: buffering, false: passing through
        internal bool? Buffering { get; private set; }
        internal MemoryStream Buffer { get; } = new();
        internal Stream InnerBody => _inner.Stream;

        internal void Decide()
        {
            if (Buffering is not null) return;
            Buffering = Eligible();
        }

        private bool Eligible()
        {
            var r = _context.Response;
            if (r.StatusCode is not (200 or 404)) return false;
            if (r.Headers.ContentEncoding.Count > 0) return false;
            if (r.Headers.ContainsKey("Content-Range")) return false;
            var ct = r.ContentType;
            if (ct is null || !ct.StartsWith("text/html", StringComparison.OrdinalIgnoreCase)) return false;
            if (ct.Contains("utf-16", StringComparison.OrdinalIgnoreCase) ||
                ct.Contains("utf-32", StringComparison.OrdinalIgnoreCase)) return false;
            if (r.ContentLength is > MaxBuffer) return false;
            return true;
        }

        public void DisableBuffering()
        {
            _inner.DisableBuffering();
        }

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
            if (Buffering == true) return; // the middleware completes after injecting
            if (_writer is not null) await _writer.FlushAsync();
            await _inner.CompleteAsync();
        }

        /// <summary>The buffer got too big or a non-stream write path was used: send what we have and pass through.</summary>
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
                var html = Insert(Buffer.GetBuffer().AsSpan(0, (int)Buffer.Length), tag(_context));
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

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
            if (owner.Buffering == false) owner.InnerBody.Flush();
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
        {
            // While buffering we hold everything back so Content-Length can be fixed.
            return owner.Buffering == true ? Task.CompletedTask : owner.InnerBody.FlushAsync(cancellationToken);
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            WriteAsync(buffer.ToArray(), CancellationToken.None).AsTask().GetAwaiter().GetResult();
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        }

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

/// <summary>The one script tag shared by the injection middleware and <c>&lt;BevelDevTools /&gt;</c>.</summary>
internal static class DevToolsScriptTag
{
    public static string Render(string devBase, string? nonce, DevToolsSiteInfo? site = null, bool liveReload = false)
    {
        var basePath = WebUtility.HtmlEncode(devBase);
        var n = string.IsNullOrEmpty(nonce) ? "" : $" nonce=\"{WebUtility.HtmlEncode(nonce)}\"";
        var s = "";
        if (site is not null)
        {
            if (site.Origin is not null) s += $" data-site-origin=\"{WebUtility.HtmlEncode(site.Origin)}\"";
            if (site.Path.Length > 0) s += $" data-site-path=\"{WebUtility.HtmlEncode(site.Path)}\"";
            if (site.PathBase.Length > 0) s += $" data-path-base=\"{WebUtility.HtmlEncode(site.PathBase)}\"";
        }
        var lr = liveReload ? " data-live-reload=\"1\"" : "";

        return $"<script type=\"module\" src=\"{basePath}/assets/toolbar.js\" data-bevel-devtools data-api=\"{basePath}/api/v1\"{s}{lr}{n}></script>";
    }
}

/// <summary>
///     The public site origin and base paths the toolbar needs to map an <c>og:image</c> URL of the deployed site to the
///     page it is open on. Only N2-sanitized public values: the origin (scheme, host, port; no userinfo, query or fragment)
///     and validated site-relative paths. Never raw configuration.
/// </summary>
internal sealed record DevToolsSiteInfo(string? Origin, string Path, string PathBase)
{
    public static DevToolsSiteInfo From(BevelOptions options, HttpRequest request)
    {
        var origin = DevToolsUrl.Sanitize(options.SiteUrl) is { } s && Uri.TryCreate(s, UriKind.Absolute, out var u)
            ? u.GetLeftPart(UriPartial.Authority)
            : null;
        var sitePath = CleanBase(options.PathBase);
        var current = sitePath.Length > 0 ? sitePath : CleanBase(request.PathBase.Value);
        return new DevToolsSiteInfo(origin, sitePath, current);
    }

    private static string CleanBase(string? value)
    {
        var p = DevToolsUrl.SanitizePath(value);
        if (p is null) return "";
        p = p.TrimEnd('/');
        return p == "/" ? "" : p;
    }
}
