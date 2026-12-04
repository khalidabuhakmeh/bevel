using Microsoft.Playwright;

namespace Bevel.Docs.UiTests;

/// <summary>The sidebar lists a folder's children only inside the folder (or when the folder is <c>expanded: true</c>).</summary>
public sealed class SidebarTests(DocsSiteFixture site) : UiTest(site)
{
    private ILocator Nav => Page.Locator("aside nav[aria-label='Sections']").First;

    [Fact]
    public async Task Inside_a_package_folder_only_its_children_are_listed_and_the_others_are_collapsed_folders()
    {
        await Page.GotoAsync(Site.BaseUrl + "/extensions/bevel-socialcards/reference/");
        await Assertions.Expect(Nav.Locator("a[href$='/extensions/bevel-socialcards/usage/']")).ToHaveCountAsync(1);
        foreach (var other in new[] { "bevel-markdown", "bevel-pagefind", "bevel-structureddata" })
        {
            await Assertions.Expect(Nav.Locator($"a[href*='/extensions/{other}/']:not([href$='/extensions/{other}/'])")).ToHaveCountAsync(0);
            var folder = Nav.Locator($"li.nav-folder:has(> a[href$='/extensions/{other}/'])");
            await Assertions.Expect(folder).ToHaveCountAsync(1);
            await Assertions.Expect(folder.Locator(".chev")).ToHaveCountAsync(1);
        }
    }

    [Fact]
    public async Task Tutorial_steps_are_listed_on_get_started_because_the_folder_is_expanded()
    {
        await Page.GotoAsync(Site.BaseUrl + "/get-started/");
        var group = Nav.Locator("li.nav-group:has(> a[href$='/get-started/tutorial/'])");
        await Assertions.Expect(group).ToHaveCountAsync(1);
        Assert.True(await group.Locator(".nav-sub a").CountAsync() >= 2);
    }

    [Fact]
    public async Task Diagnostics_children_are_listed_on_a_diagnostic_page()
    {
        await Page.GotoAsync(Site.BaseUrl + "/reference/diagnostics/bevel121/");
        var group = Nav.Locator("li.nav-group:has(> a[href$='/reference/diagnostics/'])");
        await Assertions.Expect(group).ToHaveCountAsync(1);
        await Assertions.Expect(group.Locator("a[href$='/reference/diagnostics/bevel121/']")).ToHaveCountAsync(1);
        Assert.True(await group.Locator(".nav-sub a").CountAsync() > 5);
    }
}
