namespace Bevel.Minify;

/// <summary>A content format that Bevel.Minify can minify.</summary>
public enum BevelMinifyFormat
{
    /// <summary>Cascading Style Sheets.</summary>
    Css = 0,

    /// <summary>JavaScript (including ES modules).</summary>
    JavaScript = 1,

    /// <summary>HTML.</summary>
    Html = 2
}
