using System.Globalization;
using System.Reflection;
using Bevel.Markdown.Internal;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Bevel.Markdown.Tests;

public enum RegColor { Red, Green }

public abstract class RegBase : ComponentBase { }

[MarkdownComponent]
public sealed class RegAll : ComponentBase
{
    [Parameter, EditorRequired] public string Title { get; set; } = "";
    [Parameter] public int N { get; set; }
    [Parameter] public long L { get; set; }
    [Parameter] public bool B { get; set; }
    [Parameter] public double D { get; set; }
    [Parameter] public decimal M { get; set; }
    [Parameter] public RegColor C { get; set; }
    [Parameter] public int? NI { get; set; }
    [Parameter] public RegColor? NC { get; set; }
    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Rest { get; set; }
}

[MarkdownComponent("Alias")]
public sealed class RegAliased : ComponentBase { }

// Generic container: fixtures that are deliberately invalid are open generic definitions, so a default scan of the
// test (entry) assembly never sees them; tests use the closed form RegBad<int>.
public static class RegBad<TFixture>
{
    [MarkdownComponent] public sealed class NotComponent { }
    [MarkdownComponent] public sealed class badName : ComponentBase { }
    [MarkdownComponent] public sealed class ReqFragment : ComponentBase { [Parameter, EditorRequired] public RenderFragment? Body { get; set; } }
    [MarkdownComponent("Dup")] public sealed class Dup1 : ComponentBase { }
    [MarkdownComponent("Dup")] public sealed class Dup2 : ComponentBase { }
    [MarkdownComponent] public abstract class Abstract : ComponentBase { }
}

public class ComponentRegistryTests
{
    private static readonly Assembly TestAsm = typeof(ComponentRegistryTests).Assembly;

    private static ComponentRegistry Reg(params Type[] types)
    {
        var o = new BevelMarkdownOptions { ScanEntryAssembly = false };
        o.ComponentAssemblies.Add(TestAsm);
        return new ComponentRegistry(o, _ => types);
    }

    private static MarkdownSegment Seg(string name, params (string, string)[] ps) =>
        new(Component: name, Parameters: ps.Select(p => new MarkdownSegmentParameter(p.Item1, p.Item2)).ToList());

    [Fact]
    public void Scan_finds_attributed_components_and_alias()
    {
        var o = new BevelMarkdownOptions { ScanEntryAssembly = false };
        o.ComponentAssemblies.Add(TestAsm);
        o.ComponentAssemblies.Add(TestAsm); // de-duplicated
        var specs = ComponentRegistry.Build(o, a => a.GetTypes().Where(t => t.Namespace == "Bevel.Markdown.Tests" && t.Name.StartsWith("Reg", StringComparison.Ordinal) && t.DeclaringType is null && !t.IsGenericTypeDefinition).ToArray());
        Assert.Contains("RegAll", specs.Keys);
        Assert.Contains("Alias", specs.Keys);
        Assert.DoesNotContain("RegAliased", specs.Keys);
    }

    [Fact]
    public void Public_surface_names_and_is_registered()
    {
        var r = Reg(typeof(RegAll), typeof(RegAliased));
        Assert.True(r.IsRegistered("Alias"));
        Assert.False(r.IsRegistered("regall"));
        Assert.Equal(["Alias", "RegAll"], r.Names);
    }

    [Theory]
    [InlineData(typeof(RegBad<int>.NotComponent), "NotComponent")]
    [InlineData(typeof(RegBad<int>.badName), "badName")]
    [InlineData(typeof(RegBad<int>.ReqFragment), "ReqFragment")]
    [InlineData(typeof(RegBad<int>.Abstract), "Abstract")]
    public void Bad_registration_is_BEVELMD006_and_names_type(Type type, string fragment)
    {
        var ex = Assert.Throws<BevelMarkdownException>(() => Reg(type).Names);
        Assert.Equal("BEVELMD006", ex.Id);
        Assert.Contains(fragment, ex.Message);
    }

    [Fact]
    public void Duplicate_name_lists_both_types()
    {
        // Same alias on two types stands in for a cross-assembly duplicate; the duplicate check is per-name, not per-assembly.
        var ex = Assert.Throws<BevelMarkdownException>(() => Reg(typeof(RegBad<int>.Dup1), typeof(RegBad<int>.Dup2)).Names);
        Assert.Equal("BEVELMD006", ex.Id);
        Assert.Contains("Dup1", ex.Message);
        Assert.Contains("Dup2", ex.Message);
    }

    [Fact]
    public void Partial_type_load_keeps_loaded_types()
    {
        var o = new BevelMarkdownOptions { ScanEntryAssembly = false };
        o.ComponentAssemblies.Add(TestAsm);
        var specs = ComponentRegistry.Build(o, _ => throw new ReflectionTypeLoadException([typeof(RegAliased), null], [null, new Exception()]));
        Assert.Equal(["Alias"], specs.Keys);
    }

    [Fact]
    public void Binds_every_supported_type_under_de_DE()
    {
        var old = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var r = Reg(typeof(RegAll));
            var res = ComponentBinder.Bind(r, Seg("RegAll", ("Title", "T"), ("N", "-3"), ("L", "9000000000"), ("B", "true"),
                ("D", "1.5"), ("M", "2.25"), ("C", "Green"), ("NI", "7"), ("NC", "Red")));
            Assert.True(res.Success, string.Join(";", res.Problems.Select(p => p.Message)));
            Assert.Equal(typeof(RegAll), res.Type);
            Assert.Equal("T", res.Parameters["Title"]);
            Assert.Equal(-3, res.Parameters["N"]);
            Assert.Equal(9000000000L, res.Parameters["L"]);
            Assert.Equal(true, res.Parameters["B"]);
            Assert.Equal(1.5, res.Parameters["D"]);
            Assert.Equal(2.25m, res.Parameters["M"]);
            Assert.Equal(RegColor.Green, res.Parameters["C"]);
            Assert.Equal(7, res.Parameters["NI"]);
            Assert.Equal(RegColor.Red, res.Parameters["NC"]);
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    [Fact]
    public void Unknown_component_is_003_listing_names()
    {
        var res = ComponentBinder.Bind(Reg(typeof(RegAll), typeof(RegAliased)), Seg("Nope"));
        var p = Assert.Single(res.Problems);
        Assert.Equal("BEVELMD003", p.Id);
        Assert.Contains("Alias, RegAll", p.Message);
    }

    [Theory]
    [InlineData("C", "1")]
    [InlineData("C", "green")]
    [InlineData("C", "7")]
    [InlineData("N", "abc")]
    [InlineData("B", "yes")]
    [InlineData("Nope", "x")]
    [InlineData("Rest", "x")]
    [InlineData("ChildContent", "x")]
    public void Bad_parameter_is_005(string name, string value)
    {
        var res = ComponentBinder.Bind(Reg(typeof(RegAll)), Seg("RegAll", ("Title", "T"), (name, value)));
        Assert.All(res.Problems, p => Assert.Equal("BEVELMD005", p.Id));
        Assert.NotEmpty(res.Problems);
    }

    [Fact]
    public void Duplicate_and_missing_required_are_005()
    {
        var r = Reg(typeof(RegAll));
        Assert.Contains("more than once", ComponentBinder.Bind(r, Seg("RegAll", ("Title", "a"), ("Title", "b"))).Problems[0].Message);
        var missing = ComponentBinder.Bind(r, Seg("RegAll"));
        Assert.Equal("BEVELMD005", Assert.Single(missing.Problems).Id);
        Assert.Contains("Title", missing.Problems[0].Message);
    }

    [Fact]
    public void Optional_unsupported_parameter_is_ignored_at_registration()
    {
        var spec = Reg(typeof(RegAll)).Find("RegAll")!;
        Assert.False(spec.Parameters.Single(p => p.Name == "ChildContent").Supported);
        Assert.DoesNotContain(spec.Parameters, p => p.Name == "Rest");
    }

    [Fact]
    public void Registry_is_a_lazy_singleton_in_di()
    {
        var sp = new ServiceCollection().AddBevelMarkdown(o => o.ScanEntryAssembly = false).BuildServiceProvider();
        Assert.Same(sp.GetRequiredService<ComponentRegistry>(), sp.GetRequiredService<ComponentRegistry>());
        Assert.Empty(sp.GetRequiredService<ComponentRegistry>().Names);
    }
}

public static class RegBadAttr<TFixture>
{
    [MarkdownComponent("lower")] public sealed class BadAlias : ComponentBase { }
}

public class ComponentRegistryBadAliasTests
{
    [Fact]
    public void Bad_alias_is_BEVELMD006()
    {
        var o = new BevelMarkdownOptions { ScanEntryAssembly = false };
        o.ComponentAssemblies.Add(typeof(ComponentRegistryBadAliasTests).Assembly);
        var ex = Assert.Throws<BevelMarkdownException>(() => ComponentRegistry.Build(o, _ => [typeof(RegBadAttr<int>.BadAlias)]));
        Assert.Equal("BEVELMD006", ex.Id);
        Assert.Contains("BadAlias", ex.Message);
    }
}
