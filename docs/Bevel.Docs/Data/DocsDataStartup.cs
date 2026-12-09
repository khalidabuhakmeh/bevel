using Bevel.Git;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Docs.Data;

/// <summary>Build-time services for the docs data (one startup per project).</summary>
public sealed class DocsDataStartup : IBevelDataStartup
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration) =>
        // Files with no git history (new, uncommitted, or no git) get their last-write time for both dates.
        services.AddBevelGit(o => o.Fallback = GitFallback.FileTime);
}
