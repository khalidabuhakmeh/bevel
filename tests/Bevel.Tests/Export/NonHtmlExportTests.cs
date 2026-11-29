using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Bevel.Tests;

public sealed class NonHtmlExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bevel-nonhtml-{Guid.NewGuid():N}");

    public NonHtmlExportTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Fact]
    public async Task CalendarFeed_ExportsExactBytes_AndRecordsContentType()
    {
        const string ics = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nSUMMARY:Héllo – “quoted” 日本\r\nEND:VCALENDAR\r\n";
        var dist = Path.Combine(_root, "dist");
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.Services.AddBevel(o =>
        {
            o.ExportOnStart = false;
            o.OutputPath = dist;
        });
        await using var app = builder.Build();
        app.MapStatic("/calendar.ics", () => BevelResults.Text(ics, "text/calendar; charset=utf-8"));
        app.MapStatic("/robots.txt", () => BevelResults.Text("User-agent: *\n"));

        var result = await app.ExportStaticSiteAsync(cancellationToken: TestContext.Current.CancellationToken);

        var bytes = await File.ReadAllBytesAsync(Path.Combine(dist, "calendar.ics"),
            TestContext.Current.CancellationToken);
        Assert.Equal(new UTF8Encoding(false).GetBytes(ics), bytes);

        var file = Assert.Single(result.Files, f => f.Route == "/calendar.ics");
        Assert.Equal("calendar.ics", file.RelativePath);
        Assert.Equal(bytes.Length, file.ByteCount);
        Assert.Equal("text/calendar; charset=utf-8", file.ContentType);
        Assert.Equal("text/plain; charset=utf-8",
            Assert.Single(result.Files, f => f.Route == "/robots.txt").ContentType);

        var manifest = await File.ReadAllTextAsync(Path.Combine(dist, ".bevel-output.json"),
            TestContext.Current.CancellationToken);
        Assert.Contains("text/calendar; charset=utf-8", manifest);
    }
}
