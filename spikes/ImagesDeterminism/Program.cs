using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Meziantou.Framework.Imaging;
using Meziantou.Framework.Imaging.Formats;

// usage: ImagesDeterminism <fixturesDir> <outFile.tsv> [onlyFile]
var dir = args[0];
var outFile = args[1];
var only = args.Length > 2 ? args[2] : null;
var platform = $"{RuntimeInformation.OSDescription}|{RuntimeInformation.RuntimeIdentifier}|{RuntimeInformation.ProcessArchitecture}";
var lines = new List<string> { "# " + platform, "fixture\twidth\tmode\tsrcW\tsrcH\toutW\toutH\tpixelSha\twebpSha\twebpBytes\tms\tpeakWorkingSetMB" };
Console.WriteLine($"MaxFramePixels default={ImageResourceLimits.DefaultMaxFramePixels} maxDim={ImageResourceLimits.DefaultMaxDimension} liveAlloc={ImageResourceLimits.DefaultMaxLiveAllocationBytes}");
lines.Add($"# limits framePixels={ImageResourceLimits.DefaultMaxFramePixels} maxDim={ImageResourceLimits.DefaultMaxDimension} liveAllocBytes={ImageResourceLimits.DefaultMaxLiveAllocationBytes} encodedBytes={ImageResourceLimits.DefaultMaxEncodedBytes}");

static string Sha(ReadOnlySpan<byte> b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant()[..16];

foreach (var path in Directory.GetFiles(dir).Where(f => f.EndsWith(".jpg") || f.EndsWith(".png")).OrderBy(f => f, StringComparer.Ordinal))
{
    var name = Path.GetFileName(path);
    if (only is not null && name != only) continue;
    foreach (var width in new[] { 480, 960, 1600 })
    foreach (var mode in new[] { "lossy80", "lossless" })
    {
        var sw = Stopwatch.StartNew();
        string row;
        try
        {
            using var img = Image.Load<Rgba32>(path, new ImageDecodeOptions { CmykConversion = CmykConversionOptions.Default });
            var (sw0, sh0) = (img.Width, img.Height);
            img.AutoOrient();
            if (img.Width > width) // no upscaling
            {
                var h = (int)Math.Round(img.Height * (double)width / img.Width);
                img.Resize(new ResizeOptions(width, h) { AllowUpscaling = false });
            }
            // pixel hash of the decoded+resized RGBA32 pixels
            var px = new Rgba32[img.Width * img.Height];
            img.Frames[0].CopyPixelDataTo(px, img.Width);
            var pixelSha = Sha(MemoryMarshal.AsBytes(px.AsSpan()));
            using var ms = new MemoryStream();
            var enc = mode == "lossless" ? new WebPEncoder { Compression = WebPCompression.Lossless } : new WebPEncoder { Compression = WebPCompression.Lossy, Quality = 80 };
            img.Save(ms, enc);
            var bytes = ms.ToArray();
            sw.Stop();
            var peak = Process.GetCurrentProcess().PeakWorkingSet64 / 1048576;
            row = $"{name}\t{width}\t{mode}\t{sw0}\t{sh0}\t{img.Width}\t{img.Height}\t{pixelSha}\t{Sha(bytes)}\t{bytes.Length}\t{sw.ElapsedMilliseconds}\t{peak}";
        }
        catch (Exception ex)
        {
            row = $"{name}\t{width}\t{mode}\tERROR\t{ex.GetType().Name}: {ex.Message.Replace('\n', ' ').Replace('\t', ' ')}";
        }
        Console.WriteLine(row);
        lines.Add(row);
    }
}
File.WriteAllLines(outFile, lines);
