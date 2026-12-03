namespace Bevel.SocialCards.Internal;

/// <summary>Mutable per-mapping settings, frozen at the first request/export.</summary>
internal sealed class SocialCardMappingConfig
{
    private volatile bool _frozen;
    private Type? _template;
    private string? _name;
    private string? _style;
    private string? _background;
    private SocialCardData? _defaults;
    private readonly List<string> _stylesheets = [];

    public Type? Template { get => _template; set { Guard(); _template = value; } }
    public string? Style { get => _style; set { Guard(); _style = value; } }
    public string? Background { get => _background; set { Guard(); _background = value; } }
    public SocialCardData? Defaults { get => _defaults; set { Guard(); _defaults = value; } }
    public IReadOnlyList<string> Stylesheets => _stylesheets;

    public void AddStylesheet(string path)
    {
        Guard();
        _stylesheets.Add(path);
    }

    public string? Name { get => _name; set { Guard(); _name = value; } }

    public void Freeze() => _frozen = true;

    private void Guard()
    {
        if (_frozen)
        {
            throw new InvalidOperationException(
                "The social card mapping was already used by a request or export; configure it (UseTemplate, WithStyle, …) right after MapSocialCards, before the app starts.");
        }
    }
}
