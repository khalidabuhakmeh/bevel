using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel;

internal static class DevToolsActivation
{
    /// <summary>Development host environment, not an export run, and <c>DevTools.Enabled</c>.</summary>
    public static bool IsActive(IServiceProvider sp)
    {
        return sp.GetRequiredService<IHostEnvironment>().IsDevelopment() &&
               !sp.GetRequiredService<BevelExportRequestProvider>().Request.Enabled &&
               sp.GetRequiredService<IOptions<BevelOptions>>().Value.DevTools.Enabled;
    }
}

/// <summary>
///     Adds the dev tools middleware as the outermost middleware, only when dev tools are active. When they are not,
///     nothing is added: there is no middleware, no endpoint and no service resolved. It is inserted first in the
///     startup filter list (see <c>AddBevel</c>), so it also runs before filters such as the forwarded-headers filter
///     enabled by <c>ASPNETCORE_FORWARDEDHEADERS_ENABLED</c>.
/// </summary>
internal sealed class DevToolsStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            if (DevToolsActivation.IsActive(app.ApplicationServices))
            {
                var devTools = app.ApplicationServices.GetRequiredService<IOptions<BevelOptions>>().Value.DevTools;
                devTools.Validate();
                app.UseMiddleware<DevToolsMiddleware>();
                if (devTools.DisableBrowserCache)
                    app.UseMiddleware<DevNoCacheMiddleware>();
                app.UseMiddleware<ToolbarInjectionMiddleware>();
            }

            next(app);
        };
    }
}
