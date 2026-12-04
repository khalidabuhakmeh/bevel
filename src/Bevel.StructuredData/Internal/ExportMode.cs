using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Bevel.StructuredData.Internal;

/// <summary>Detects whether the app is running a static export.</summary>
internal interface IExportModeDetector
{
    bool IsExportMode { get; }
}

/// <summary>
///     Bevel core's detector is internal, so this mirrors it (as Bevel.Pagefind does): <c>BevelOptions.ExportOnStart</c>, else
///     <c>--bevel-build</c> / <c>--bevel-build=</c> arguments, else <c>BEVEL_BUILD</c> = <c>true</c> or <c>1</c>.
/// </summary>
internal sealed class ExportModeDetector(IServiceProvider services) : IExportModeDetector
{
    public bool IsExportMode => IsExport(services);

    internal static bool IsExport(IServiceProvider sp)
    {
        var configured = sp.GetService<IOptions<BevelOptions>>()?.Value.ExportOnStart;
        if (configured is not null) return configured.Value;
        foreach (var arg in Environment.GetCommandLineArgs().Skip(1))
            if (string.Equals(arg, "--bevel-build", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("--bevel-build=", StringComparison.OrdinalIgnoreCase))
                return true;
        var env = Environment.GetEnvironmentVariable("BEVEL_BUILD");
        return string.Equals(env, "true", StringComparison.OrdinalIgnoreCase) || env == "1";
    }
}
