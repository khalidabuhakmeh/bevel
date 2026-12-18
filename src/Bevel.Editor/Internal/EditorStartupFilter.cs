using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.Editor.Internal;

/// <summary>
///     Mounts <see cref="EditorMiddleware" /> only when running in <c>Development</c>, not exporting, and both Bevel
///     DevTools and <c>Bevel.Editor</c> are enabled. Zero middleware is registered in Production or during static export.
/// </summary>
internal sealed class EditorStartupFilter : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        return app =>
        {
            var sp = app.ApplicationServices;
            var env = sp.GetRequiredService<IHostEnvironment>();
            var export = sp.GetRequiredService<BevelExportRequestProvider>();
            var bevel = sp.GetRequiredService<IOptions<BevelOptions>>().Value;
            var editor = sp.GetRequiredService<IOptions<BevelEditorOptions>>().Value;

            if (env.IsDevelopment() && !export.Request.Enabled && bevel.DevTools.Enabled && editor.Enabled)
                app.UseMiddleware<EditorMiddleware>();

            next(app);
        };
    }
}
