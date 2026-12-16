using Bevel.StructuredData.Internal;

namespace Bevel.StructuredData.Tests;

public class ListNodeTests
{
    private sealed class Links : ISiteLinks
    {
        public string To(object item) => throw new NotSupportedException();
        public string To<TPage>(object itemOrRouteValues) where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string To<TPage>() where TPage : Microsoft.AspNetCore.Components.IComponent => throw new NotSupportedException();
        public string Asset(string path) => path;
        public string AbsoluteUrl(string url) => url.StartsWith('/') ? "https://example.com/base" + url : url;
    }

    private static string Json(StructuredDataNode n) =>
        JsonLdSerializer.Serialize(NodeWriter.Write(n, new NodeWriteContext(new Links(), false)));

    [Fact]
    public void ItemListPositionsAndCount()
    {
        var json = Json(new ItemListNode
        {
            Name = "L",
            Items = [new ListItemNode { Name = "a", Url = "/a" }, new ListItemNode { Id = "/x#i", Item = new ProductNode { Name = "P", Url = "/p" } }],
        });
        Assert.Equal("""{"@type":"ItemList","name":"L","numberOfItems":2,"itemListElement":[{"@type":"ListItem","position":1,"name":"a","url":"https://example.com/base/a"},{"@type":"ListItem","@id":"https://example.com/base/x#i","position":2,"item":{"@type":"Product","name":"P","url":"https://example.com/base/p"}}]}""", json);
    }

    [Fact]
    public void EmptyItemListOmitsElements()
    {
        Assert.Equal("""{"@type":"ItemList"}""", Json(new ItemListNode()));
    }

    [Fact]
    public void StandaloneListItemHasNoPosition()
    {
        Assert.Equal("""{"@type":"ListItem","name":"a"}""", Json(new ListItemNode { Name = "a" }));
    }

    [Fact]
    public void CollectionPageInGraph()
    {
        var page = new CollectionPageNode
        {
            Name = "C", Description = "d", Url = "/c",
            MainEntity = new ItemListNode { Items = [new ListItemNode { Name = "a", Url = "/a" }] },
        };
        var r = GraphBuilder.Build([page], new BevelStructuredDataOptions(), new NodeWriteContext(new Links(), false), new JsonLdDocumentRules());
        Assert.Equal("""{"@context":"https://schema.org","@graph":[{"@type":"CollectionPage","name":"C","description":"d","url":"https://example.com/base/c","mainEntity":{"@type":"ItemList","numberOfItems":1,"itemListElement":[{"@type":"ListItem","position":1,"name":"a","url":"https://example.com/base/a"}]}}]}""", JsonLdSerializer.Serialize(r.Document!));
        Assert.Empty(r.Issues);
    }
}
