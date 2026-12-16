using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.Minify.Internal;

/// <summary>Decides whether minification is active for the current request or export render.</summary>
internal sealed class MinifyActivation(IHostEnvironment environment, IOptions<BevelMinifyOptions> options)
{
    private readonly BevelMinifyOptions _options = options.Value;

    /// <summary>True during an export, outside Development, or when <see cref="BevelMinifyOptions.MinifyInDevelopment" /> is set.</summary>
    public bool IsActive(HttpContext context) =>
        BevelExport.IsExporting(context) || !environment.IsDevelopment() || _options.MinifyInDevelopment;
}
