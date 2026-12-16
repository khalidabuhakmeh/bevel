using Bevel.StructuredData.Internal;

namespace Bevel.StructuredData.Tests;

public class ProductGroupNodeTests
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

    private static GraphResult Build(StructuredDataNode n) =>
        GraphBuilder.Build([n], new BevelStructuredDataOptions(), new NodeWriteContext(new Links(), false), new JsonLdDocumentRules());

    [Fact]
    public void GoldenJsonWithResolution()
    {
        var json = Json(new ProductGroupNode
        {
            Name = "Shirt", Description = "d", Url = "/shirt", Brand = new BrandNode { Name = "Acme" }, ProductGroupId = "G1",
            VariesBy = ["size", "https://schema.org/color"],
            HasVariant = [new ProductNode { Name = "Shirt S", Images = ["/s.png"], Url = "/shirt?s" }],
        });
        Assert.Equal("""{"@type":"ProductGroup","name":"Shirt","description":"d","url":"https://example.com/base/shirt","brand":{"@type":"Brand","name":"Acme"},"productGroupID":"G1","variesBy":["https://schema.org/size","https://schema.org/color"],"hasVariant":{"@type":"Product","name":"Shirt S","image":"https://example.com/base/s.png","url":"https://example.com/base/shirt?s"}}""", json);
    }

    [Fact]
    public void RulesWarnForMissingRecommended()
    {
        var r = Build(new ProductGroupNode { Name = "G" });
        Assert.Equal(3, r.Issues.Count(i => i.Code == "BEVEL121" && i.NodeType == "ProductGroup"));
        Assert.DoesNotContain(r.Issues, i => i.IsError);
    }

    [Fact]
    public void RulesNoWarningsWhenComplete()
    {
        var r = Build(new ProductGroupNode { Name = "G", ProductGroupId = "x", VariesBy = ["size"], HasVariant = [new ProductNode { Name = "v", Offers = [new OfferNode { Price = 1m, PriceCurrency = "USD", Availability = OfferAvailability.InStock, PriceValidUntil = new DateOnly(2099, 1, 1) }] }] });
        Assert.Empty(r.Issues);
    }

    [Fact]
    public void NamedVariantWithoutOffers_HasNoFalsePositive()
    {
        var r = Build(new ProductGroupNode { Name = "G", ProductGroupId = "x", VariesBy = ["size"], HasVariant = [new ProductNode { Name = "v" }] });
        Assert.Empty(r.Issues);
    }

    [Fact]
    public void InvalidVariantProduct_IsValidated()
    {
        var r = Build(new ProductGroupNode { Name = "G", ProductGroupId = "x", VariesBy = ["size"], HasVariant = [new ProductNode()] });
        Assert.Contains(r.Issues, i => i.Code == "BEVEL120" && i.NodeType == "Product" && i.Property == "name");
    }

    [Fact]
    public void VariantWithInvalidOffer_IsValidated()
    {
        var r = Build(new ProductGroupNode { Name = "G", ProductGroupId = "x", VariesBy = ["size"], HasVariant = [new ProductNode { Name = "v", Offers = [new OfferNode()] }] });
        Assert.Contains(r.Issues, i => i.Code == "BEVEL120" && i.Property == "offers.price");
    }
}
