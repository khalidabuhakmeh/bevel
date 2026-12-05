namespace Bevel.Ecommerce.UiTests;

/// <summary>Same semantics as Bevel.Docs.UiTests: skip browser tests when Chromium is absent, fail when BEVEL_UI_TESTS_REQUIRED=1.</summary>
public static class BrowserAvailability
{
    public const string InstallHint =
        "Playwright browsers not installed: run `pwsh tests/Bevel.Ecommerce.UiTests/bin/Debug/net10.0/playwright.ps1 install chromium` (set BEVEL_UI_TESTS_REQUIRED=1 to fail instead of skip).";

    public static bool Required => Environment.GetEnvironmentVariable("BEVEL_UI_TESTS_REQUIRED") == "1";

    public static bool ChromiumInstalled { get; } = Detect();

    public static void EnsureOrSkip()
    {
        if (ChromiumInstalled) return;
        if (Required) throw new InvalidOperationException(InstallHint);
        Assert.Skip(InstallHint);
    }

    private static bool Detect()
    {
        var env = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
        if (env == "0") return true;
        var root = !string.IsNullOrEmpty(env) ? env : OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", "ms-playwright")
            : OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches", "ms-playwright")
                : Path.Combine(Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } x
                    ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"), "ms-playwright");
        return Directory.Exists(root) && Directory.EnumerateDirectories(root, "chromium-*").Any();
    }
}
