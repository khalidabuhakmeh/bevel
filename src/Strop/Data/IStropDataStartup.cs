using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Strop;

/// <summary>
///     Optional hook (at most one per project, in <c>Data/**/*.cs</c>) that registers the services
///     build-time loaders can depend on. Typically it calls the same shared extension method the app's
///     <c>Program.cs</c> calls, so loaders and the running app are configured identically.
///     Implementations need a public parameterless constructor.
/// </summary>
public interface IStropDataStartup
{
    /// <summary>Registers services that the data loaders and prebuild-time code can use.</summary>
    void ConfigureServices(IServiceCollection services, IConfiguration configuration);
}
