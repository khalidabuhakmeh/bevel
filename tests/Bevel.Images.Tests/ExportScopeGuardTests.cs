using Bevel.Images.Internal;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Images.Tests;

/// <summary>Which scopes may prepare images while a static export runs.</summary>
public sealed class ExportScopeGuardTests : ImagesScopeTestBase
{
    [Fact]
    public async Task A_live_request_scope_registers_dev_variants_while_an_export_runs_but_other_scopes_throw()
    {
        using var root = Build();
        using var running = root.GetRequiredService<BevelExportProgress>().Begin();
        using (var request = root.CreateScope())
        {
            var http = new DefaultHttpContext { RequestServices = request.ServiceProvider };
            root.GetRequiredService<IHttpContextAccessor>().HttpContext = http;
            var r = await request.ServiceProvider.GetRequiredService<IBevelImages>()
                .PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"), Ct);
            Assert.True(r.IsOptimized);
            Assert.True(root.GetRequiredService<DevVariantRegistry>().Count > 0);
            Assert.Equal(0, root.GetRequiredService<ImageRequirementCollector>().TotalCount);

            // A different scope while that request is current (captured or unrelated) is still refused.
            using var other = root.CreateScope();
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await other.ServiceProvider.GetRequiredService<IBevelImages>().PrepareAsync(new BevelImageRequest("/pics/baseline.jpg"), Ct));
        }

        root.GetRequiredService<IHttpContextAccessor>().HttpContext = null;
    }
}
