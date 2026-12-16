namespace Bevel.Minify;

/// <summary>
///     Endpoint metadata that opts a response out of automatic minification. Add it with
///     <c>SkipMinification()</c> or <c>WithMetadata(new SkipMinificationAttribute())</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class SkipMinificationAttribute : Attribute;
