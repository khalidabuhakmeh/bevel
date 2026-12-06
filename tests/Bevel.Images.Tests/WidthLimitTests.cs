using Bevel.Images.Internal;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>Bounds on candidate widths for requests, markers and configured options.</summary>
public sealed class WidthLimitTests : ImagesScopeTestBase
{
    [Fact]
    public async Task The_public_request_rejects_too_many_or_too_large_widths()
    {
        using var root = Build();
        using var scope = root.CreateScope();
        var images = scope.ServiceProvider.GetRequiredService<IBevelImages>();
        var many = Enumerable.Range(1, ImageLimits.MaxWidths + 1).Select(static i => i * 10).ToArray();
        await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { Widths = many }, Ct));
        await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { Widths = [ImageLimits.MaxWidth + 1] }, Ct));
        await Assert.ThrowsAsync<ImageDiagnosticException>(async () =>
            await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg") { Widths = [0] }, Ct));
        // Duplicates count once; the limit itself is allowed.
        var ok = await images.PrepareAsync(new BevelImageRequest("/pics/baseline.jpg")
            { Widths = [.. Enumerable.Range(1, ImageLimits.MaxWidths).Select(static i => i * 10), 10, 10] }, Ct);
        Assert.True(ok.IsOptimized);
    }

    [Theory]
    [InlineData("1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17")]
    [InlineData("99999")]
    [InlineData("0")]
    public async Task A_marker_with_out_of_bounds_widths_is_malformed_and_kept(string widths)
    {
        using var root = Build();
        using var scope = root.CreateScope();
        var html = $"<img data-bevel-image data-bevel-widths=\"{widths}\" src=\"/pics/baseline.jpg\" alt=\"\">";
        var result = await scope.ServiceProvider.GetRequiredService<IBevelImages>().RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.DoesNotContain("<picture", result);
        Assert.Contains(_log, static m => m.Contains("BEVEL136", StringComparison.Ordinal));
        Assert.Equal(0, root.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public async Task A_marker_with_a_huge_widths_attribute_is_rejected_without_parsing_it()
    {
        using var root = Build();
        using var scope = root.CreateScope();
        var widths = string.Join(',', Enumerable.Range(1, 20000));
        var html = $"<img data-bevel-image data-bevel-widths=\"{widths}\" src=\"/pics/baseline.jpg\" alt=\"\">";
        var result = await scope.ServiceProvider.GetRequiredService<IBevelImages>().RewriteHtmlAsync(html, cancellationToken: Ct);
        Assert.DoesNotContain("<picture", result);
        Assert.Contains(_log, static m => m.Contains("BEVEL136", StringComparison.Ordinal) && m.Contains("longer than"));
        Assert.Equal(0, root.GetRequiredService<DevVariantRegistry>().Count);
    }

    [Fact]
    public void Configured_options_and_rule_widths_are_bounded_too()
    {
        var tooMany = Enumerable.Range(1, ImageLimits.MaxWidths + 1).Select(static i => i * 10).ToList();
        Assert.Contains(ImagesOptionsValidator.Errors(new BevelImagesOptions { Widths = tooMany }), static e => e.Contains("at most 16"));
        Assert.Contains(ImagesOptionsValidator.Errors(new BevelImagesOptions { Widths = [ImageLimits.MaxWidth + 1] }), static e => e.Contains("16384"));
        var o = new BevelImagesOptions();
        o.Rules.Add("pics/**", r => r.Widths = tooMany);
        Assert.Contains(ImagesOptionsValidator.Errors(o), static e => e.StartsWith("Rules[0]", StringComparison.Ordinal) && e.Contains("at most 16"));
        Assert.Empty(ImagesOptionsValidator.Errors(new BevelImagesOptions { Widths = [.. tooMany.Take(ImageLimits.MaxWidths), 10] }));
        Assert.Empty(ImagesOptionsValidator.Errors(new BevelImagesOptions { Widths = [ImageLimits.MaxWidth] }));
    }
}
