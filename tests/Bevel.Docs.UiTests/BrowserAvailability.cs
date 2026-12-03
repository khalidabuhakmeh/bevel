namespace Bevel.Docs.UiTests;

/// <summary>Detects whether Playwright's Chromium is installed; UI tests skip (or fail when required) otherwise.</summary>
public static class BrowserAvailability
{
    public const string InstallHint =
        "Playwright browsers not installed: run `pwsh tests/Bevel.Docs.UiTests/bin/Debug/net10.0/playwright.ps1 install chromium` (set BEVEL_UI_TESTS_REQUIRED=1 to fail instead of skip).";

    public static bool Required => Environment.GetEnvironmentVariable("BEVEL_UI_TESTS_REQUIRED") == "1";

    public static bool ChromiumInstalled { get; } = Detect();

    /// <summary>Skips the current test with a clear message, or fails when BEVEL_UI_TESTS_REQUIRED=1.</summary>
    public static void EnsureOrSkip(string? reason = null)
    {
        if (reason is null && ChromiumInstalled) return;
        var message = reason ?? InstallHint;
        if (Required) throw new InvalidOperationException(message);
        Assert.Skip(message);
    }

    private static bool Detect()
    {
        var env = Environment.GetEnvironmentVariable("PLAYWRIGHT_BROWSERS_PATH");
        if (env == "0") return true; // browsers bundled in the package; trust it
        var root = !string.IsNullOrEmpty(env) ? env : OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", "ms-playwright")
            : OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Caches", "ms-playwright")
                : Path.Combine(Environment.GetEnvironmentVariable("XDG_CACHE_HOME") is { Length: > 0 } x
                    ? x : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache"), "ms-playwright");
        return Directory.Exists(root) && Directory.EnumerateDirectories(root, "chromium-*").Any();
    }
}
