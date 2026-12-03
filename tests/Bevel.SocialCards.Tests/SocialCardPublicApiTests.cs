using System.Reflection;

namespace Bevel.SocialCards.Tests;

public sealed class SocialCardPublicApiTests
{
    private static IEnumerable<Type> Referenced(Type t)
    {
        yield return t;
        if (t.HasElementType) foreach (var e in Referenced(t.GetElementType()!)) yield return e;
        if (t.IsGenericType) foreach (var a in t.GetGenericArguments()) foreach (var e in Referenced(a)) yield return e;
    }

    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static IEnumerable<(string Where, Type Type)> PublicSignatures(Type t)
    {
        if (t.BaseType is { } b) yield return (t + " base", b);
        foreach (var i in t.GetInterfaces()) yield return (t + " interface", i);
        foreach (var f in t.GetFields(All).Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly))
            yield return ($"{t}.{f.Name}", f.FieldType);
        foreach (var p in t.GetProperties(All).Where(p => (p.GetMethod ?? p.SetMethod)!.IsPublic || (p.GetMethod ?? p.SetMethod)!.IsFamily))
            yield return ($"{t}.{p.Name}", p.PropertyType);
        foreach (var m in t.GetMethods(All).Where(m => m.IsPublic || m.IsFamily || m.IsFamilyOrAssembly))
        {
            yield return ($"{t}.{m.Name} return", m.ReturnType);
            foreach (var p in m.GetParameters()) yield return ($"{t}.{m.Name}({p.Name})", p.ParameterType);
        }

        foreach (var c in t.GetConstructors(All).Where(c => c.IsPublic || c.IsFamily))
            foreach (var p in c.GetParameters()) yield return ($"{t}.ctor({p.Name})", p.ParameterType);
    }

    [Fact]
    public void No_Meziantou_types_in_public_signatures()
    {
        var asm = typeof(BevelSocialCardOptions).Assembly;
        var exported = asm.GetExportedTypes();
        Assert.NotEmpty(exported);
        var leaks = exported
            .SelectMany(PublicSignatures)
            .SelectMany(s => Referenced(s.Type).Select(r => (s.Where, Type: r)))
            .Where(x => x.Type.Assembly.GetName().Name!.StartsWith("Meziantou.", StringComparison.Ordinal))
            .Select(x => $"{x.Where}: {x.Type}")
            .ToList();
        Assert.Empty(leaks);
    }

    [Fact]
    public void Engine_types_are_internal()
    {
        var asm = typeof(BevelSocialCardOptions).Assembly;
        Assert.DoesNotContain(asm.GetExportedTypes(), t => t.Namespace?.Contains("Internal", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void Expected_public_types_are_exported()
    {
        var names = typeof(BevelSocialCardOptions).Assembly.GetExportedTypes().Select(t => t.Name).ToHashSet();
        foreach (var n in new[] { "SocialCardMeta", "SocialCardUrls", "SocialCardMappingBuilder", "SocialCardStyles", "SocialCardData", "ISocialCardRenderer", "SocialCardComponent" })
            Assert.Contains(n, names);
    }

    [Fact]
    public void Provenance_flags_are_not_public_and_the_snapshot_ctor_shape_is_unchanged()
    {
        var t = typeof(SocialCardOptionsSnapshot);
        Assert.DoesNotContain(t.GetProperties(BindingFlags.Public | BindingFlags.Instance), p => p.Name is "BackgroundFromCard" or "StylesheetsFromCard");
        var ctor = Assert.Single(t.GetConstructors(), c => c.GetParameters().Length > 1);
        Assert.Equal(
            ["Width", "Height", "TemplateType", "Layout", "Dir", "Style", "Background", "Stylesheets"],
            ctor.GetParameters().Select(p => p.Name!).ToArray());
    }
}
