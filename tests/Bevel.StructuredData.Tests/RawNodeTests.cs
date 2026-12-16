using Bevel.StructuredData.Internal;

namespace Bevel.StructuredData.Tests;

public class RawNodeTests
{
    private sealed class Links : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
        public string AbsoluteUrl(string url) => url.StartsWith('/') ? "https://example.com" + url : url;
    }

    private static readonly ISiteLinks L = new Links();

    private static GraphResult Build(bool export = false, params StructuredDataNode[] nodes) =>
        GraphBuilder.Build(nodes, new BevelStructuredDataOptions(), new NodeWriteContext(L, export), new JsonLdDocumentRules());

    private static string Doc(GraphResult r) => JsonLdSerializer.Serialize(r.Document!);

    [Fact]
    public void MergesIntoGraph()
    {
        var r = Build(false, new RawStructuredDataNode { Type = " Recipe ", Id = "/r#x", Properties = new Dictionary<string, object?> { ["name"] = "Pie", ["skip"] = null } });
        Assert.Equal("""{"@context":"https://schema.org","@graph":[{"@type":"Recipe","@id":"https://example.com/r#x","name":"Pie"}]}""", Doc(r));
    }

    [Fact]
    public void EmptyTypeIsErrorAndOmitted()
    {
        var r = Build(false, new RawStructuredDataNode { Type = "  " }, new RawStructuredDataNode { Type = "Thing" });
        Assert.Contains(r.Issues, i => i.Code == "BEVEL120");
        Assert.Equal("""{"@context":"https://schema.org","@graph":[{"@type":"Thing"}]}""", Doc(r));
    }

    [Fact]
    public void OnlyInvalidNodeYieldsNoDocument()
    {
        var r = Build(false, new RawStructuredDataNode { Type = "" });
        Assert.Null(r.Document);
        Assert.Contains(r.Issues, i => i.Code == "BEVEL120");
    }

    [Fact]
    public void ReservedKeysReportedContextIgnored()
    {
        var r = Build(false, new RawStructuredDataNode
        {
            Type = "Thing",
            Properties = new Dictionary<string, object?> { ["@id"] = "x", ["@type"] = "y", ["@context"] = "z", ["a"] = 1 },
        });
        Assert.Equal(2, r.Issues.Count(i => i.Code == "BEVEL120"));
        Assert.Equal("""{"@context":"https://schema.org","@graph":[{"@type":"Thing","a":1}]}""", Doc(r));
    }

    [Fact]
    public void NestedNodesAndRefsNormalized()
    {
        var r = Build(false, new RawStructuredDataNode
        {
            Type = "Thing",
            Properties = new Dictionary<string, object?>
            {
                ["author"] = new PersonNode { Name = "A", Url = "/a" },
                ["parts"] = new List<object?> { new NodeRef("/p#1"), "s" },
                ["raw"] = "/not-resolved",
            },
        });
        Assert.Equal("""{"@context":"https://schema.org","@graph":[{"@type":"Thing","author":{"@type":"Person","name":"A","url":"https://example.com/a"},"parts":[{"@id":"https://example.com/p#1"},"s"],"raw":"/not-resolved"}]}""", Doc(r));
    }

    [Fact]
    public void ExtraOverridesProperties()
    {
        var r = Build(false, new RawStructuredDataNode
        {
            Type = "Thing",
            Properties = new Dictionary<string, object?> { ["a"] = 1 },
            Extra = new Dictionary<string, object?> { ["a"] = 2 },
        });
        Assert.Contains("\"a\":2", Doc(r));
    }

    [Fact]
    public void DuplicateIdReported()
    {
        var r = Build(false,
            new RawStructuredDataNode { Type = "Thing", Id = "/x#1", Properties = new Dictionary<string, object?> { ["a"] = 1 } },
            new OrganizationNode { Id = "/x#1", Name = "O" });
        Assert.Contains(r.Issues, i => i.Code == "BEVEL122");
    }

    [Fact]
    public void ScriptEndIsEscaped()
    {
        var r = Build(false, new RawStructuredDataNode { Type = "Thing", Properties = new Dictionary<string, object?> { ["a"] = "</script><b>" } });
        Assert.DoesNotContain("</script>", Doc(r));
    }

    [Fact]
    public void ExportValidationPasses()
    {
        var r = Build(true, new RawStructuredDataNode { Type = "Recipe", Properties = new Dictionary<string, object?> { ["name"] = "Pie" } });
        Assert.NotNull(r.Document);
        Assert.DoesNotContain(r.Issues, i => i.IsError);
    }
}
