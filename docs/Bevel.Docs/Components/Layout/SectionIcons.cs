namespace Bevel.Docs.Components.Layout;

/// <summary>Material Symbols ligature per docs section slug (see DESIGN.md "Icons").</summary>
public static class SectionIcons
{
    public static string For(string slug) => slug switch
    {
        "get-started" => "rocket_launch",
        "content" => "dataset",
        "pages" => "alt_route",
        "deploy" => "construction",
        "recipes" => "menu_book",
        "reference" => "code",
        "help" => "help",
        "community" => "groups",
        "blog" => "edit_note",
        _ => "article",
    };
}
