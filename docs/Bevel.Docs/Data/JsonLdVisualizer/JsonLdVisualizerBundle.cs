using System.Reflection;
using Bevel.StructuredData;

namespace Bevel.Docs.Data;

/// <summary>A serialized Google guidance rule exported directly from <c>Bevel.StructuredData</c>.</summary>
/// <param name="Key">Display name used in diagnostic messages.</param>
/// <param name="Scope"><c>node</c>, <c>productOffer</c>, <c>eventOffer</c>, <c>merchantListing</c> or <c>merchantOffer</c>.</param>
/// <param name="Names">Schema.org <c>@type</c> values this entry applies to.</param>
/// <param name="Required">Properties whose absence is an error (BEVEL120).</param>
/// <param name="Recommended">Properties whose absence is a warning (BEVEL121).</param>
/// <param name="DocUrl">Google Search Central documentation URL.</param>
/// <param name="GoogleType">False when Google does not define rich results for the type (for example <c>TechArticle</c>).</param>
public sealed record GuidanceRuleEntry(
    string Key,
    string Scope,
    IReadOnlyList<string> Names,
    IReadOnlyList<string> Required,
    IReadOnlyList<string> Recommended,
    string DocUrl,
    bool GoogleType);

/// <summary>A starter JSON-LD or HTML snippet shown in the visualizer preset bar.</summary>
public sealed record VisualizerPreset(
    string Id,
    string Label,
    string Summary,
    string Input,
    bool IsHtml = false,
    bool HasIntentionalIssues = false);

/// <summary>
///     Build-time bundle for the JSON-LD visualizer, generated from <see cref="GoogleGuidance"/> so the browser linter
///     never drifts from <c>Bevel.StructuredData</c>.
/// </summary>
public sealed record JsonLdVisualizerBundle(
    string CheckedOn,
    IReadOnlyList<GuidanceRuleEntry> Rules,
    IReadOnlyList<VisualizerPreset> Presets);

/// <summary>Loads <see cref="JsonLdVisualizerBundle"/> from <c>Bevel.StructuredData</c> rules and curated presets.</summary>
public sealed class JsonLdVisualizerLoader : IBevelDataLoader<JsonLdVisualizerBundle>
{
    public string Name => "JsonLdVisualizer";

    public Task<JsonLdVisualizerBundle> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default)
    {
        context.RegisterInputFile("@/src/Bevel.StructuredData/Internal/Rules/GoogleGuidance.cs");
        context.RegisterInputFile("@/src/Bevel.StructuredData/Internal/Rules/JsonLdDocumentRules.cs");

        // Bevel.Prebuild compiles Data/ into a dynamic assembly, so read internal GoogleGuidance via reflection
        // to avoid expanding Bevel.StructuredData's public API. JsonLdVisualizerBundleTests verifies exact parity.
        var guidanceType = typeof(StructuredDataGraph).Assembly
            .GetType("Bevel.StructuredData.Internal.GoogleGuidance", throwOnError: true)!;
        const BindingFlags StaticPublic = BindingFlags.Public | BindingFlags.Static;

        var checkedOn = (string)(guidanceType.GetField("CheckedOn", StaticPublic)?.GetRawConstantValue()
            ?? throw new InvalidOperationException("GoogleGuidance.CheckedOn not found."));
        var types = (Array)(guidanceType.GetField("Types", StaticPublic)?.GetValue(null)
            ?? throw new InvalidOperationException("GoogleGuidance.Types not found."));

        var rules = new List<GuidanceRuleEntry>();
        foreach (var g in types)
            rules.Add(Map(g!, "node"));

        foreach (var (fieldName, scope) in new[]
        {
            ("ProductOffer", "productOffer"),
            ("EventOffer", "eventOffer"),
            ("MerchantListing", "merchantListing"),
            ("MerchantOffer", "merchantOffer"),
        })
        {
            var entry = guidanceType.GetField(fieldName, StaticPublic)?.GetValue(null)
                ?? throw new InvalidOperationException($"GoogleGuidance.{fieldName} not found.");
            rules.Add(Map(entry, scope));
        }

        return Task.FromResult(new JsonLdVisualizerBundle(checkedOn, rules, BuildPresets()));
    }

    private static GuidanceRuleEntry Map(object g, string scope)
    {
        var t = g.GetType();
        T Prop<T>(string name) => (T)(t.GetProperty(name)?.GetValue(g)
            ?? throw new InvalidOperationException($"GoogleGuidance.TypeGuidance.{name} not found."));
        return new(
            Prop<string>("Key"),
            scope,
            Prop<string[]>("Names"),
            Prop<string[]>("Required"),
            Prop<string[]>("Recommended"),
            Prop<string>("DocUrl"),
            Prop<bool>("GoogleType"));
    }

    private static List<VisualizerPreset> BuildPresets() =>
    [
        new("blog-post", "Blog post", "Connected WebSite, Organization, Person, BlogPosting, and BreadcrumbList graph.",
            """
            {
              "@context": "https://schema.org",
              "@graph": [
                {
                  "@type": "WebSite",
                  "@id": "https://example.com/#website",
                  "name": "Bevel Dispatch",
                  "url": "https://example.com/",
                  "inLanguage": "en",
                  "publisher": { "@id": "https://example.com/#org" }
                },
                {
                  "@type": "Organization",
                  "@id": "https://example.com/#org",
                  "name": "Bevel Studio",
                  "url": "https://example.com/",
                  "logo": "https://example.com/img/logo-512.png",
                  "sameAs": [
                    "https://github.com/khalidabuhakmeh/bevel"
                  ]
                },
                {
                  "@type": "Person",
                  "@id": "https://example.com/authors/megan/#author",
                  "name": "Megan Liu",
                  "url": "https://example.com/authors/megan/",
                  "jobTitle": "Principal Engineer"
                },
                {
                  "@type": "BlogPosting",
                  "@id": "https://example.com/posts/static-sites/#article",
                  "headline": "Shipping static sites with ASP.NET Core",
                  "description": "How to render typed Markdown and Razor pages into fast static HTML.",
                  "url": "https://example.com/posts/static-sites/",
                  "image": [
                    "https://example.com/cards/static-sites.png"
                  ],
                  "datePublished": "2026-11-12",
                  "dateModified": "2026-12-01",
                  "author": [
                    { "@id": "https://example.com/authors/megan/#author" }
                  ],
                  "publisher": { "@id": "https://example.com/#org" },
                  "isPartOf": { "@id": "https://example.com/#website" }
                },
                {
                  "@type": "BreadcrumbList",
                  "@id": "https://example.com/posts/static-sites/#breadcrumb",
                  "itemListElement": [
                    {
                      "@type": "ListItem",
                      "position": 1,
                      "name": "Home",
                      "item": "https://example.com/"
                    },
                    {
                      "@type": "ListItem",
                      "position": 2,
                      "name": "Blog",
                      "item": "https://example.com/posts/"
                    },
                    {
                      "@type": "ListItem",
                      "position": 3,
                      "name": "Shipping static sites with ASP.NET Core"
                    }
                  ]
                }
              ]
            }
            """),
        new("product-commerce", "Product & reviews", "Product graph with Brand, Offer, AggregateRating, Review, and BreadcrumbList.",
            """
            {
              "@context": "https://schema.org",
              "@graph": [
                {
                  "@type": "WebSite",
                  "@id": "https://shop.example.com/#website",
                  "name": "Bevel & Bottle",
                  "url": "https://shop.example.com/",
                  "publisher": { "@id": "https://shop.example.com/#org" }
                },
                {
                  "@type": "Organization",
                  "@id": "https://shop.example.com/#org",
                  "name": "Bevel & Bottle",
                  "url": "https://shop.example.com/",
                  "logo": "https://shop.example.com/img/logo-512.png"
                },
                {
                  "@type": "Product",
                  "@id": "https://shop.example.com/products/cold-brew/#product",
                  "name": "Copper Kettle Cold Brew Concentrate",
                  "description": "Small-batch concentrate brewed for 18 hours with single-origin beans.",
                  "image": [
                    "https://shop.example.com/img/cold-brew-1200.jpg"
                  ],
                  "sku": "BB-CB-500",
                  "url": "https://shop.example.com/products/cold-brew/",
                  "brand": {
                    "@type": "Brand",
                    "name": "Bevel & Bottle"
                  },
                  "offers": {
                    "@type": "Offer",
                    "price": 18.00,
                    "priceCurrency": "USD",
                    "availability": "https://schema.org/InStock",
                    "itemCondition": "https://schema.org/NewCondition",
                    "priceValidUntil": "2027-12-31",
                    "url": "https://shop.example.com/products/cold-brew/",
                    "seller": { "@id": "https://shop.example.com/#org" }
                  },
                  "aggregateRating": {
                    "@type": "AggregateRating",
                    "ratingValue": 4.8,
                    "ratingCount": 142,
                    "bestRating": 5,
                    "worstRating": 1
                  },
                  "review": [
                    {
                      "@type": "Review",
                      "author": {
                        "@type": "Person",
                        "name": "Jordan Lee"
                      },
                      "datePublished": "2026-10-14",
                      "reviewBody": "Smooth chocolate notes and zero bitterness over ice.",
                      "reviewRating": {
                        "@type": "Rating",
                        "ratingValue": 5,
                        "bestRating": 5,
                        "worstRating": 1
                      }
                    }
                  ]
                },
                {
                  "@type": "BreadcrumbList",
                  "@id": "https://shop.example.com/products/cold-brew/#breadcrumb",
                  "itemListElement": [
                    {
                      "@type": "ListItem",
                      "position": 1,
                      "name": "Shop",
                      "item": "https://shop.example.com/"
                    },
                    {
                      "@type": "ListItem",
                      "position": 2,
                      "name": "Coffee",
                      "item": "https://shop.example.com/categories/coffee/"
                    },
                    {
                      "@type": "ListItem",
                      "position": 3,
                      "name": "Copper Kettle Cold Brew Concentrate"
                    }
                  ]
                }
              ]
            }
            """),
        new("event", "Event", "Conference event with Place, PostalAddress, ticket Offer, organizer, and performer.",
            """
            {
              "@context": "https://schema.org",
              "@graph": [
                {
                  "@type": "Organization",
                  "@id": "https://conf.example.com/#org",
                  "name": "Bevel Conf",
                  "url": "https://conf.example.com/",
                  "logo": "https://conf.example.com/img/logo-512.png"
                },
                {
                  "@type": "Person",
                  "@id": "https://conf.example.com/speakers/priya/#person",
                  "name": "Priya Patel",
                  "jobTitle": "Staff Runtime Engineer"
                },
                {
                  "@type": "Event",
                  "@id": "https://conf.example.com/2027/#event",
                  "name": "Bevel Conf 2027",
                  "description": "One-day conference on fast static sites, Razor, and web performance.",
                  "startDate": "2027-05-14T09:00:00-07:00",
                  "endDate": "2027-05-14T17:30:00-07:00",
                  "eventStatus": "https://schema.org/EventScheduled",
                  "eventAttendanceMode": "https://schema.org/OfflineEventAttendanceMode",
                  "image": [
                    "https://conf.example.com/cards/bevel-conf-2027.png"
                  ],
                  "url": "https://conf.example.com/2027/",
                  "location": {
                    "@type": "Place",
                    "name": "Portland Design Hall",
                    "address": {
                      "@type": "PostalAddress",
                      "streetAddress": "412 NW Couch St",
                      "addressLocality": "Portland",
                      "addressRegion": "OR",
                      "postalCode": "97209",
                      "addressCountry": "US"
                    }
                  },
                  "offers": {
                    "@type": "Offer",
                    "price": 149,
                    "priceCurrency": "USD",
                    "availability": "https://schema.org/InStock",
                    "url": "https://conf.example.com/2027/tickets/"
                  },
                  "organizer": { "@id": "https://conf.example.com/#org" },
                  "performer": [
                    { "@id": "https://conf.example.com/speakers/priya/#person" }
                  ]
                }
              ]
            }
            """),
        new("profile-page", "Author profile", "ProfilePage linked to a Person entity, Organization, and BreadcrumbList.",
            """
            {
              "@context": "https://schema.org",
              "@graph": [
                {
                  "@type": "Organization",
                  "@id": "https://example.com/#org",
                  "name": "Bevel Docs Team",
                  "url": "https://example.com/",
                  "logo": "https://example.com/img/logo-512.png"
                },
                {
                  "@type": "Person",
                  "@id": "https://example.com/authors/megan/#author",
                  "name": "Megan Liu",
                  "url": "https://example.com/authors/megan/",
                  "image": "https://example.com/img/megan.jpg",
                  "jobTitle": "Principal Engineer",
                  "description": "Writes about ASP.NET Core performance and static publishing.",
                  "sameAs": [
                    "https://github.com/example"
                  ]
                },
                {
                  "@type": "ProfilePage",
                  "@id": "https://example.com/authors/megan/#profile",
                  "name": "Megan Liu — Author Profile",
                  "url": "https://example.com/authors/megan/",
                  "dateCreated": "2024-03-10",
                  "dateModified": "2026-12-01",
                  "mainEntity": { "@id": "https://example.com/authors/megan/#author" }
                },
                {
                  "@type": "BreadcrumbList",
                  "@id": "https://example.com/authors/megan/#breadcrumb",
                  "itemListElement": [
                    {
                      "@type": "ListItem",
                      "position": 1,
                      "name": "Home",
                      "item": "https://example.com/"
                    },
                    {
                      "@type": "ListItem",
                      "position": 2,
                      "name": "Authors",
                      "item": "https://example.com/authors/"
                    },
                    {
                      "@type": "ListItem",
                      "position": 3,
                      "name": "Megan Liu"
                    }
                  ]
                }
              ]
            }
            """),
        new("broken-example", "Broken graph (fix me)",
            "HTML page with two unmerged JSON-LD scripts, a raw </script>, a dangling @id, a conflicting @id, and missing properties.",
            """
            <!doctype html>
            <html lang="en">
            <head>
              <title>Draft Article</title>
              <script type="application/ld+json">
              {
                "@context": "https://schema.org",
                "@type": "BlogPosting",
                "@id": "https://example.com/draft/#article",
                "headline": "Why raw script tags break JSON-LD",
                "description": "Watch out for </script> inside JSON strings.",
                "datePublished": "2026-12-10",
                "author": { "@id": "https://example.com/#missing-author" },
                "publisher": { "@id": "https://example.com/#org" }
              }
              </script>
              <script type="application/ld+json">
              {
                "@context": "https://schema.org",
                "@graph": [
                  {
                    "@type": "Organization",
                    "@id": "https://example.com/#org",
                    "name": "Old Name Inc."
                  },
                  {
                    "@type": "Organization",
                    "@id": "https://example.com/#org",
                    "name": "New Name LLC",
                    "logo": "https://example.com/logo.png"
                  },
                  {
                    "@type": "BreadcrumbList",
                    "@id": "https://example.com/draft/#breadcrumb",
                    "itemListElement": [
                      {
                        "@type": "ListItem",
                        "position": 1,
                        "name": "Home"
                      }
                    ]
                  }
                ]
              }
              </script>
            </head>
            </html>
            """,
            IsHtml: true,
            HasIntentionalIssues: true),
    ];
}
