using System.Globalization;
using System.Reflection;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Formats;
using ImagingImage = Meziantou.Framework.Imaging.Image;

namespace Bevel.Images.Internal;

/// <summary>
/// <see cref="IImageEncoder"/> over Meziantou.Framework.Imaging. Pipeline: decode to Rgba32 (CMYK via
/// <see cref="CmykConversionOptions.Default"/>), AutoOrient, downscale by width (bicubic, encoded working space, never
/// upscale), WebP. Filter and working space are the library defaults the determinism spike hashed, pinned explicitly.
/// </summary>
internal sealed class MeziantouImageEncoder : IImageEncoder
{
    private const ResamplingFilter Filter = ResamplingFilter.Bicubic;
    private const ResizeWorkingSpace WorkingSpace = ResizeWorkingSpace.Encoded;

    /// <summary>
    /// Upper bound for a non-seekable source that must be buffered, and for encoded bytes the library reads from any
    /// source. 128 MiB covers a 40 MP photo with headroom. Exceeding it is reported as BEVEL132 pass-through.
    /// </summary>
    internal const long MaxSourceBytes = 128L * 1024 * 1024;

    /// <summary>Frame ceiling for identification/decoding; larger animations are over the limit (BEVEL132).</summary>
    internal const int MaxFrames = 256;

    private readonly long _maxSourcePixels;
    private readonly ImageConfiguration _configuration;

    public MeziantouImageEncoder(long maxSourcePixels = 40_000_000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSourcePixels, 1);
        _maxSourcePixels = maxSourcePixels;
        var defaults = ImageResourceLimits.Default;
        // Identify and decode share these limits so MaxSourcePixels also bounds animated scans (frame count and total pixels are
        // capped before any pixel work) and the encoded-byte read cap matches the non-seekable buffering cap.
        _configuration = new ImageConfiguration
        {
            Limits = new ImageResourceLimits
            {
                MaxWidth = defaults.MaxWidth,
                MaxHeight = defaults.MaxHeight,
                MaxFramePixels = maxSourcePixels,
                MaxFrames = MaxFrames,
                MaxTotalPixels = Math.Min(defaults.MaxTotalPixels,
                    maxSourcePixels > long.MaxValue / MaxFrames ? long.MaxValue : maxSourcePixels * MaxFrames),
                MaxEncodedBytes = MaxSourceBytes,
            },
        };
        EncoderVersion = BuildVersion();
    }

    public string EncoderVersion { get; }

    /// <summary>
    /// AVIF encode settings, pinned so output does not drift with library defaults. Effort 4 is the measured knee: about the same
    /// size as the library default (5) in noticeably less time. Chroma is 4:2:0, alpha is always lossless in the container.
    /// </summary>
    internal const int AvifEffort = 4;

    private const AvifChromaSubsampling AvifChroma = AvifChromaSubsampling.Ratio420;

    public string EncoderVersionFor(OutputFormat format) => format == OutputFormat.Avif ? _avifVersion : EncoderVersion;

    private string _avifVersion => EncoderVersion + string.Create(CultureInfo.InvariantCulture,
        $";avif:effort={AvifEffort},chroma={AvifChroma},bitdepth=8,metadata=discard,tiling=off");

    private static string BuildVersion()
    {
        var asm = typeof(ImagingImage).Assembly;
        var version = asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                      ?? asm.GetName().Version?.ToString() ?? "unknown";
        var plus = version.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            version = version[..plus];
        }

        var d = new WebPEncoder();
        // Library defaults for SharpYuv/Effort are part of the fingerprint so a package bump that changes them re-keys the cache.
        return string.Create(CultureInfo.InvariantCulture,
            $"meziantou-imaging/{version};pipeline=1;rgba32;autoorient;resize={Filter}/{WorkingSpace}/noupscale;cmyk=default;webp:effort={d.Effort},sharpyuv={d.SharpYuv},alphaq={d.AlphaQuality},clearTransparent={d.ClearTransparentColors}");
    }

    public async Task<ImageProbe> ProbeAsync(Stream source, string? fileName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        cancellationToken.ThrowIfCancellationRequested();
        MemoryStream? buffer = null;
        try
        {
            // SVG by extension is decided before any buffering, so an oversized .svg is a silent pass-through.
            if (HasSvgExtension(fileName))
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ImageProbe.Failed(PassThroughReason.Svg, "SVG is passed through.", SourceImageFormat.Svg);
            }

            var input = source;
            if (!source.CanSeek)
            {
                buffer = await BufferAsync(source, cancellationToken).ConfigureAwait(false);
                if (buffer is null)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return OverBufferCap();
                }

                input = buffer;
            }

            return await ProbeSeekableAsync(input, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex, SourceImageFormat.Other);
        }
        finally
        {
            if (buffer is not null)
            {
                await buffer.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// Reads a non-seekable source into memory, at most <see cref="MaxSourceBytes"/>. Returns <see langword="null"/> when the
    /// cap is exceeded. Cancellation is checked after every read (including the one that returns EOF), even if the stream
    /// itself ignores the token. The caller owns and disposes the result.
    /// </summary>
    private static async Task<MemoryStream?> BufferAsync(Stream source, CancellationToken ct)
    {
        var buffer = new MemoryStream();
        try
        {
            var chunk = new byte[81920];
            while (true)
            {
                var n = await source.ReadAsync(chunk, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                if (n == 0)
                {
                    break;
                }

                if (buffer.Length + n > MaxSourceBytes)
                {
                    await buffer.DisposeAsync().ConfigureAwait(false);
                    return null;
                }

                await buffer.WriteAsync(chunk.AsMemory(0, n), ct).ConfigureAwait(false);
            }

            buffer.Position = 0;
            return buffer;
        }
        catch
        {
            await buffer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static ImageProbe OverBufferCap() =>
        ImageProbe.Failed(PassThroughReason.TooLarge,
            $"Non-seekable source is larger than the {MaxSourceBytes} byte buffering limit.");

    /// <summary>Probes from the stream's current position (the start of the image) and restores that position.</summary>
    private async Task<ImageProbe> ProbeSeekableAsync(Stream source, CancellationToken ct)
    {
        var start = source.Position;
        try
        {
            // Sniff the head for SVG before any decoder sees it.
            var head = new byte[1024];
            var read = 0;
            int n;
            while (read < head.Length &&
                   (n = await source.ReadAsync(head.AsMemory(read), ct).ConfigureAwait(false)) > 0)
            {
                read += n;
            }

            ct.ThrowIfCancellationRequested();
            source.Position = start;
            if (LooksLikeSvg(head.AsSpan(0, read)))
            {
                return ImageProbe.Failed(PassThroughReason.Svg, "SVG is passed through.", SourceImageFormat.Svg);
            }

            return await ProbeCoreAsync(source, ct).ConfigureAwait(false);
        }
        finally
        {
            source.Position = start;
        }
    }

    private async Task<ImageProbe> ProbeCoreAsync(Stream source, CancellationToken ct)
    {
        var start = source.Position;
        try
        {
            var info = await ImagingImage.IdentifyAsync(source,
                    new ImageIdentifyOptions { Configuration = _configuration, Mode = ImageIdentifyMode.FullScan }, ct)
                .ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var format = Map(info.Format);
            var orientation = info.Metadata.Orientation;
            var swap = orientation is Meziantou.Framework.Imaging.Metadata.ExifOrientation.LeftTop
                or Meziantou.Framework.Imaging.Metadata.ExifOrientation.RightTop
                or Meziantou.Framework.Imaging.Metadata.ExifOrientation.RightBottom
                or Meziantou.Framework.Imaging.Metadata.ExifOrientation.LeftBottom;
            var (w, h) = swap ? (info.Height, info.Width) : (info.Width, info.Height);
            var animated = info.IsAnimated == true || (info.FrameCount > 1 &&
                                                       format is SourceImageFormat.Gif or SourceImageFormat.WebP
                                                           or SourceImageFormat.Png);
            var alpha = info.MayHaveTransparency == true;

            // MaxSourcePixels applies to every handled format, animated included.
            if (format != SourceImageFormat.Other && (long)w * h > _maxSourcePixels)
            {
                return new ImageProbe(format, w, h, animated, alpha, PassThroughReason.TooLarge,
                    $"Source is {w}x{h} ({(long)w * h} pixels), over MaxSourcePixels {_maxSourcePixels}.");
            }

            var reason = format switch
            {
                SourceImageFormat.Jpeg or SourceImageFormat.Png or SourceImageFormat.Gif when animated =>
                    PassThroughReason.Animated,
                SourceImageFormat.WebP => animated ? PassThroughReason.Animated : PassThroughReason.AlreadyWebP,
                SourceImageFormat.Other or SourceImageFormat.Avif => PassThroughReason.UnsupportedFormat,
                _ => PassThroughReason.None,
            };
            return new ImageProbe(format, w, h, animated, alpha, reason);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (ImageResourceLimitException ex)
        {
            // Over the decode limits: still report the intrinsic size from the header (no pixels are allocated or decoded),
            // so a page can keep a plain <img> from shifting. The pass-through reason and diagnostic are unchanged.
            var failure = Failure(ex, SourceImageFormat.Other);
            var size = await TryHeaderSizeAsync(source, start, ct).ConfigureAwait(false);
            return size is { } sz ? failure with { Format = sz.Format, Width = sz.Width, Height = sz.Height } : failure;
        }
        catch (Exception ex)
        {
            return Failure(ex, SourceImageFormat.Other);
        }
    }

    /// <summary>Header-only identify under the library's default limits, applying EXIF orientation. <c>null</c> when it cannot be read.</summary>
    private static async Task<(SourceImageFormat Format, int Width, int Height)?> TryHeaderSizeAsync(Stream source, long start, CancellationToken ct)
    {
        try
        {
            source.Position = start;
            var info = await ImagingImage.IdentifyAsync(source,
                new ImageIdentifyOptions { Mode = ImageIdentifyMode.Header }, ct).ConfigureAwait(false);
            var swap = info.Metadata.Orientation is Meziantou.Framework.Imaging.Metadata.ExifOrientation.LeftTop
                or Meziantou.Framework.Imaging.Metadata.ExifOrientation.RightTop
                or Meziantou.Framework.Imaging.Metadata.ExifOrientation.RightBottom
                or Meziantou.Framework.Imaging.Metadata.ExifOrientation.LeftBottom;
            var (w, h) = swap ? (info.Height, info.Width) : (info.Width, info.Height);
            return w > 0 && h > 0 ? (Map(info.Format), w, h) : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public async Task<EncodeResult> EncodeAsync(Stream source, VariantSpec spec, Stream output, string? fileName = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();

        MemoryStream? buffer = null;
        MemoryStream? encoded = null;
        try
        {
            ImageProbe? failure = null;
            int width = 0, height = 0;
            try
            {
                // The decoder needs random access. Seekable sources are read from their current position; others are
                // buffered once, bounded by MaxSourceBytes, and the temporary buffer is disposed below.
                Stream input = source;
                if (HasSvgExtension(fileName))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return Pass(ImageProbe.Failed(PassThroughReason.Svg, "SVG is passed through.",
                        SourceImageFormat.Svg));
                }

                if (!source.CanSeek)
                {
                    buffer = await BufferAsync(source, cancellationToken).ConfigureAwait(false);
                    if (buffer is null)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        return Pass(OverBufferCap());
                    }

                    input = buffer;
                }

                var start = input.Position;
                var probe = await ProbeSeekableAsync(input, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (probe.ShouldPassThrough)
                {
                    return Pass(probe);
                }

                input.Position = start;
                using var img = await ImagingImage.LoadAsync<Rgba32>(input,
                    new ImageDecodeOptions
                        { Configuration = _configuration, CmykConversion = CmykConversionOptions.Default },
                    cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                img.AutoOrient(cancellationToken);
                if (img.Width > spec.Width)
                {
                    var h = Math.Max(1, (int)Math.Round(img.Height * (double)spec.Width / img.Width));
                    img.Resize(
                        new ResizeOptions(spec.Width, h)
                            { AllowUpscaling = false, Filter = Filter, WorkingSpace = WorkingSpace },
                        cancellationToken);
                }

                ImageEncoder encoder = spec.Format == OutputFormat.Avif
                    ? new AvifEncoder
                    {
                        Compression = spec.Lossless ? AvifCompression.Lossless : AvifCompression.Lossy,
                        Quality = spec.Quality,
                        Effort = AvifEffort,
                        ChromaSubsampling = AvifChroma,
                        BitDepth = 8,
                        AutoTiling = false,
                        MetadataHandling = MetadataHandling.DiscardUnsupported,
                    }
                    : spec.Lossless
                        ? new WebPEncoder { Compression = WebPCompression.Lossless }
                        : new WebPEncoder { Compression = WebPCompression.Lossy, Quality = spec.Quality };

                // Encode to memory first so decode/encode failures never touch the caller's stream.
                encoded = new MemoryStream();
                await img.SaveAsync(encoded, encoder, cancellationToken).ConfigureAwait(false);
                (width, height) = (img.Width, img.Height);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                failure = Failure(ex, SourceImageFormat.Other);
            }

            if (failure is not null)
            {
                return Pass(failure);
            }

            // Copy outside the decode/encode handler: an output IO failure may leave partial bytes, so it must propagate
            // instead of being reported as pass-through.
            encoded!.Position = 0;
            await encoded.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
            return new EncodeResult(true, width, height);
        }
        finally
        {
            if (encoded is not null)
            {
                await encoded.DisposeAsync().ConfigureAwait(false);
            }

            if (buffer is not null)
            {
                await buffer.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    private static EncodeResult Pass(ImageProbe p) => new(false, p.Width, p.Height, p.PassThrough, p.Message);

    private static ImageProbe Failure(Exception ex, SourceImageFormat format) =>
        ex is ImageResourceLimitException
            ? ImageProbe.Failed(PassThroughReason.TooLarge, ex.Message, format)
            : ImageProbe.Failed(PassThroughReason.Unreadable, $"{ex.GetType().Name}: {ex.Message}", format);

    private static SourceImageFormat Map(ImageFormat format) => format switch
    {
        ImageFormat.Jpeg => SourceImageFormat.Jpeg,
        ImageFormat.Png => SourceImageFormat.Png,
        ImageFormat.Gif => SourceImageFormat.Gif,
        ImageFormat.WebP => SourceImageFormat.WebP,
        ImageFormat.Avif => SourceImageFormat.Avif,
        _ => SourceImageFormat.Other,
    };

    private static bool HasSvgExtension(string? name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        var q = name.IndexOfAny(['?', '#']);
        var path = q >= 0 ? name[..q] : name;
        return path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ||
               path.EndsWith(".svgz", StringComparison.OrdinalIgnoreCase);
    }

    private static bool LooksLikeSvg(ReadOnlySpan<byte> head)
    {
        var text = System.Text.Encoding.UTF8.GetString(head).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return text.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
               || ((text.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
                    text.StartsWith("<!--", StringComparison.Ordinal) ||
                    text.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase))
                   && text.Contains("<svg", StringComparison.OrdinalIgnoreCase));
    }
}
