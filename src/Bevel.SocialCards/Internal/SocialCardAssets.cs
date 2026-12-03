using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Bevel.SocialCards.Internal;

/// <summary>
///     The asset source handed to the engine and cache. Lookup order: configured fonts (resolved against the content root
///     when relative) and web-root files under <c>/_card/assets/</c> → content-root files under the same prefix → package
///     resources. Code-level paths such as <c>cards/bg.png</c> are found in <c>wwwroot</c> first, then relative to the
///     content root. Card-data paths use <c>/_card/web/</c>, which only ever reads from <c>wwwroot</c>.
/// </summary>
internal sealed class SocialCardAssets
{
    private readonly Lazy<ISocialCardAssetSource> _source;

    public SocialCardAssets(IOptions<BevelSocialCardOptions> options, IHostEnvironment env, IServiceProvider services)
    {
        _source = new Lazy<ISocialCardAssetSource>(() =>
        {
            var web = services.GetService<IWebHostEnvironment>();
            var webRoot = web?.WebRootFileProvider;
            var primary = new FileSocialCardAssetSource(webRoot, web?.WebRootPath);
            foreach (var f in options.Value.Fonts)
            {
                primary.Map(SocialCardAssetUrls.ForFont(f), Path.IsPathRooted(f.Path) ? f.Path : Path.GetFullPath(f.Path, env.ContentRootPath));
            }

            return new CompositeSocialCardAssetSource(
                primary,
                new FileSocialCardAssetSource(webRoot, web?.WebRootPath, FileSocialCardAssetSource.WebOnlyPrefix),
                new FileSocialCardAssetSource(env.ContentRootFileProvider, env.ContentRootPath),
                EmbeddedSocialCardAssetSource.Instance);
        });
    }

    public ISocialCardAssetSource Source => _source.Value;
}
