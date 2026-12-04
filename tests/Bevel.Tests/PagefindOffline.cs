using System.Runtime.CompilerServices;

namespace Bevel.Tests;

// The sample registers Bevel.Pagefind, which downloads a binary at export time. Tests must not need the network.
internal static class PagefindOffline
{
    [ModuleInitializer]
    internal static void Init() => Environment.SetEnvironmentVariable("Pagefind__Enabled", "false");
}
