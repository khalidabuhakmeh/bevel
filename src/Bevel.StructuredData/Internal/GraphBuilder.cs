using System.Text.Json;

namespace Bevel.StructuredData.Internal;

/// <summary>The merged document and every diagnostic produced while building it.</summary>
internal sealed record GraphResult(Dictionary<string, object?>? Document, IReadOnlyList<StructuredDataIssue> Issues);

/// <summary>Merges site nodes and page nodes into one <c>@graph</c>: auto-refs, de-duplication by <c>@id</c>, rule checks.</summary>
internal static class GraphBuilder
{
    public static GraphResult Build(IReadOnlyList<StructuredDataNode> pageNodes, BevelStructuredDataOptions options,
        NodeWriteContext ctx, IJsonLdDocumentRules rules, TimeProvider? time = null)
    {
        var nodes = new List<StructuredDataNode>();
        var hasWebSite = false;
        var hasOrg = false;
        string? webSiteId = null, orgId = null;

        if (options.IncludeSiteNodesOnEveryPage)
        {
            if (options.OrganizationName is not null)
            {
                hasOrg = true;
                orgId = StructuredDataIds.Organization(ctx.Links);
                nodes.Add(new OrganizationNode
                {
                    Id = orgId, Name = options.OrganizationName, Url = options.OrganizationUrl ?? "/", Logo = options.OrganizationLogo,
                    SameAs = options.OrganizationSameAs is { Count: > 0 } s ? s.ToList() : null,
                });
            }

            if (options.SiteName is not null)
            {
                hasWebSite = true;
                webSiteId = StructuredDataIds.WebSite(ctx.Links);
                nodes.Insert(0, new WebSiteNode
                {
                    Id = webSiteId, Name = options.SiteName, AlternateName = options.SiteAlternateName, Description = options.SiteDescription,
                    Url = options.SiteUrl ?? "/", InLanguage = options.Language,
                    Publisher = hasOrg ? new NodeRef(orgId!) : null,
                });
            }
        }

        foreach (var n in pageNodes)
        {
            nodes.Add(n is ArticleNode a
                ? a with
                {
                    IsPartOf = a.IsPartOf ?? (hasWebSite ? new NodeRef(webSiteId!) : null),
                    Publisher = a.Publisher ?? (hasOrg ? new NodeRef(orgId!) : null),
                }
                : n);
        }

        var merchant = new List<Dictionary<string, object?>>();
        var graph = new List<Dictionary<string, object?>>();
        var byId = new Dictionary<string, (Dictionary<string, object?> Node, string Json)>(StringComparer.Ordinal);
        foreach (var node in nodes)
        {
            var d = NodeWriter.Write(node, ctx);
            if (d.Count == 0) continue;
            if (node is ProductNode { Target: ProductResultTarget.MerchantListing }) merchant.Add(d);
            if (d.TryGetValue("@id", out var idObj) && idObj is string id)
            {
                var json = JsonLdSerializer.Serialize(d);
                if (byId.TryGetValue(id, out var first))
                {
                    if (d.Count == 1 || first.Json == json) continue; // bare reference or identical duplicate: collapse
                    if (first.Node.Count == 1) // earlier entry was only a reference: the full node wins
                    {
                        graph[graph.IndexOf(first.Node)] = d;
                        byId[id] = (d, json);
                        continue;
                    }

                    ctx.Error(Diagnostics.DuplicateId,
                        $"Two nodes share @id '{DiagnosticText.Safe(id)}' with different content; the first is kept.");
                    continue;
                }

                byId[id] = (d, json);
            }

            graph.Add(d);
        }

        if (graph.Count == 0) return new GraphResult(null, ctx.Diagnostics);
        var doc = new Dictionary<string, object?> { ["@context"] = "https://schema.org", ["@graph"] = graph };

        using var parsed = JsonDocument.Parse(JsonLdSerializer.Serialize(doc));
        var today = DateOnly.FromDateTime((time ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        var found = new List<StructuredDataIssue>();
        foreach (var m in merchant)
        {
            using var md = JsonDocument.Parse(JsonLdSerializer.Serialize(m));
            found.AddRange(JsonLdDocumentRules.CheckMerchantListing(md.RootElement.Clone(), parsed.RootElement, today)
                .Select(i => i with { NodeType = i.NodeType ?? "Product", DocUrl = i.DocUrl ?? GoogleGuidance.MerchantListing.DocUrl }));
        }

        // Warnings first so they are recorded before an error fails the page in export mode.
        foreach (var i in found.OrderBy(static i => i.IsError ? 1 : 0))
            ctx.Report(i);
        var issues = new List<StructuredDataIssue>(ctx.Diagnostics);
        issues.AddRange(rules.Check(parsed.RootElement));
        return new GraphResult(doc, issues);
    }
}
