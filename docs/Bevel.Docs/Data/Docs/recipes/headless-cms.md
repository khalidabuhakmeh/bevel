---
title: Load content from a headless CMS
description: Fetch posts from Contentful (or Sanity) at build time with a data loader, keep the token out of your output, and render the result safely.
order: 9
since: "0.10"
---

Bevel can build a site from a headless CMS with one data loader. The loader calls the CMS API during `dotnet build` and returns typed records that pages read from `ISiteData` like any other dataset.

```csharp title="Data/Post.cs"
public sealed record Post(
    [property: Unique] string Slug,
    string Title,
    string Summary,
    string BodyMarkdown,
    DateTimeOffset PublishedAt,
    string? AuthorName,
    string? HeroImageUrl);
```

This recipe walks through Contentful first, followed by a short Sanity variant.

<Screenshot Src="/img/recipes/headless-cms-flow-light.png" Dark="/img/recipes/headless-cms-flow-dark.png" Alt="Three-stage pipeline showing a headless CMS API fetched once at build time by an IBevelDataLoader into validated Post records and deployed as static HTML." Caption="Fetch headless CMS entries once during the build so visitors never hit the CMS API." />

## When to use it

Use a CMS when people who do not use Git need to edit content. If you are the only editor, Markdown files in `Data/` are simpler: no token, no quota, and no network during builds. See <xref:content/loaders> for how loaders work.

## Loader

The loader walks every page with Contentful's cursor pagination. `include=2` makes Contentful return linked entries and
assets in the same responses, so it never needs a request per image or author.

```csharp title="Data/ContentfulPostLoader.cs"
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

[DataSet("BlogPosts")]
public sealed class ContentfulPostLoader
    : IBevelDataLoader<IReadOnlyList<Post>>
{
    private static readonly Uri Base =
        new("https://cdn.contentful.com");
    private static readonly HttpClient Http = new();

    public string Name => "BlogPosts";

    public async Task<IReadOnlyList<Post>> LoadAsync(
        BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var config = context.Configuration
            .GetSection("Bevel:Contentful");
        // Escape IDs from config before they go into a URL path.
        var space = Uri.EscapeDataString(
            Require(config, "SpaceId"));
        var environment = Uri.EscapeDataString(
            config["Environment"] ?? "master");
        var token = Require(config, "DeliveryToken");

        // Every parameter except limit is locked into the
        // cursor, so they all go on the first request.
        var next = $"/spaces/{space}/environments/{environment}" +
                   "/entries?content_type=blogPost" +
                   "&include=2&cursor=true";
        var items = new List<JsonNode>();
        var assets = new Dictionary<string, JsonNode>();
        var entries = new Dictionary<string, JsonNode>();

        while (next is not null)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, NextUrl(next, space, environment));
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", token);

            using var response = await Http.SendAsync(
                request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException(
                    Explain(response.StatusCode));

            var root = JsonNode.Parse(
                await response.Content.ReadAsStringAsync(
                    cancellationToken))!;
            foreach (var item in root["items"]!.AsArray())
                items.Add(item!);

            // Linked assets and entries arrive in "includes".
            Collect(root["includes"]?["Asset"], assets);
            Collect(root["includes"]?["Entry"], entries);

            // The last page has no "pages.next".
            next = (string?)root["pages"]?["next"];
        }

        var posts = items.Select(item =>
        {
            var fields = item["fields"]!;
            var authorId = LinkId(fields["author"]);
            var imageId = LinkId(fields["heroImage"]);
            var imageUrl = imageId is not null
                && assets.TryGetValue(imageId, out var asset)
                    ? (string?)asset["fields"]?["file"]?["url"]
                    : null;

            return new Post(
                Slug: (string)fields["slug"]!,
                Title: (string)fields["title"]!,
                Summary: (string?)fields["summary"] ?? "",
                BodyMarkdown: (string?)fields["body"] ?? "",
                PublishedAt: DateTimeOffset.Parse(
                    (string)fields["publishedAt"]!),
                AuthorName: authorId is not null
                    && entries.TryGetValue(authorId, out var author)
                        ? (string?)author["fields"]?["name"]
                        : null,
                // File URLs are protocol-relative: "//images...".
                HeroImageUrl: imageUrl is null
                    ? null
                    : "https:" + imageUrl);
        })
        .OrderByDescending(p => p.PublishedAt)
        .ToList();

        context.Log($"Contentful: {posts.Count} blog posts.");
        return posts;
    }

    private static string Require(IConfiguration config, string key)
        => config[key] is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException(
                $"Missing configuration: Bevel:Contentful:{key}.");

    // The token goes with every request, so only follow links
    // that stay on the Contentful host and this space.
    private static Uri NextUrl(
        string link, string space, string env)
    {
        var uri = link.StartsWith('/')
            && !link.StartsWith("//")
            && !link.Contains('\\')
            && !link.Any(char.IsControl)
                ? new Uri(Base, link)
                : null;
        var prefix = $"/spaces/{space}/environments/{env}/entries";
        if (uri is null
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.Host != Base.Host
            || !uri.IsDefaultPort
            || !uri.AbsolutePath.StartsWith(
                prefix, StringComparison.Ordinal))
            throw new InvalidOperationException(
                "Contentful sent an unexpected 'pages.next' link.");
        return uri;
    }

    private static string? LinkId(JsonNode? link)
        => (string?)link?["sys"]?["id"];

    private static void Collect(
        JsonNode? list, Dictionary<string, JsonNode> into)
    {
        if (list is not JsonArray array) return;
        foreach (var node in array)
            into[(string)node!["sys"]!["id"]!] = node;
    }

    private static string Explain(HttpStatusCode status)
        => (int)status switch
        {
            402 => "Contentful returned 402: over the quota.",
            429 => "Contentful returned 429: rate limit hit. "
                   + "Build again in a moment.",
            401 => "Contentful returned 401: check "
                   + "Bevel:Contentful:DeliveryToken.",
            _ => $"Contentful returned {(int)status} {status}."
        };
}
```

## Design notes

- **No `skip`.** Contentful says not to use `skip` to walk a whole collection and to use cursor pagination instead. You
  send `cursor=true` on the first request, then follow `pages.next` until it is missing. Cursor responses have no
  `total`.
- **`pages.next` is checked.** The token is sent on every request, so a link from a response is only followed if it is a
  relative path (one leading `/`, no `\`, no control characters) that resolves to `https://cdn.contentful.com` and this
  space's entries. Otherwise, the build fails. Without this check, a bad link could send your token to another host. The
  error never includes the token or the URL.
- **No `order`.** All parameters except `limit` are locked into the cursor. Contentful does not document `order` with
  `cursor=true`, so the loader sorts in C#.
- **Page size.** The loader uses the default `limit`. If you have many entries, add `limit` to the first request, within
  Contentful's response size limit.
- **Links.** The loader collects `includes` from every page and resolves links after the last one. Linked entries that
  are already in `items` are not repeated in `includes`.
- **Drafts.** It reads published content only, so drafts never reach the site.
- **`HttpClient`.** It is static because the loader runs once per build and needs no startup registration. If you
  already register services in an `IBevelDataStartup`, take an `IHttpClientFactory` instead (<xref:content/loaders>).
- **Field names.** The code assumes a `blogPost` content type with `slug`, `title`, `summary`, `body`, `publishedAt`,
  `author` and `heroImage` fields. Rename them to match yours.

## Configuration and secrets

Put the values that are not secret in `appsettings.json`:

```json title="appsettings.json"
{
    "Bevel": {
        "Contentful": {
            "SpaceId": "your-space-id",
            "Environment": "master"
        }
    }
}
```

Keep the delivery token out of the repository:

- **On your machine (Development):**

```bash title="Terminal"
dotnet user-secrets set "Bevel:Contentful:DeliveryToken" "<token>"
```

- **Release exports and CI:** set the environment variable `Bevel__Contentful__DeliveryToken` (Release builds run in Production and ignore user secrets). Environment variables win over user secrets.

> [!WARNING]
> Loader output is embedded in generated code. Never return the API token or values derived from the token in a dataset.

## Always refetch

Bevel skips the data step when no file has changed, and it cannot see a CMS change. Tell it to run every build:

```xml title="MySite.csproj"
<PropertyGroup>
    <BevelPrebuildAlwaysRun>true</BevelPrebuildAlwaysRun>
</PropertyGroup>
```

As of 0.10, IDE design-time builds stay offline and do not call the CMS. If the fetched content is unchanged, the
project does not recompile. See <xref:MSBuild.BevelPrebuildAlwaysRun>.

## When the CMS fails

A non-success response throws, and a thrown loader fails the build. Throwing on HTTP errors ensures you never publish a site with
missing content.

- `402` and `429` mean quota or rate limit. The loader says so in the message.
- Contentful Free allows 100,000 API calls a month, pooled across its APIs, and it is a hard cap. Cursor pagination with
  `include` keeps a content type to a few requests per build.
- Do not add per-entry or per-asset requests. Use `include` instead.

## Render CMS content safely

Treat all CMS payloads as untrusted input.

- **Plain fields** (title, summary): print them with Razor `@`. Razor encodes them.
- **Markdown fields:** render with `Bevel.Markdown` and `AllowRawHtml = false`.
  See <xref:extensions/bevel-markdown/usage#raw-html-and-untrusted-content>. `DisableHtml` is not a full sanitizer, so run
  content from untrusted authors through one too.
- **Rich Text (Contentful) and Portable Text (Sanity):** these are JSON trees, not HTML. Render them with your own Razor
  components, one per node type, rather than converting to a raw HTML string. This recipe does not cover that. Follow
  the vendor docs: [Contentful Rich Text](https://www.contentful.com/developers/docs/concepts/rich-text/)
  and [Portable Text](https://www.portabletext.org/).
- **URLs:** check the scheme before you put a CMS value in `href` or `src`. A `javascript:` link is a script.

```csharp title="Data/SafeUrl.cs"
public static class SafeUrl
{
    private static readonly string[] Schemes =
        ["https", "http", "mailto", "tel"];

    /// <summary>
    /// Returns the URL if it is safe to emit, otherwise "#".
    /// </summary>
    public static string Allow(string? value)
    {
        var url = value?.Trim();
        if (string.IsNullOrEmpty(url)
            || url.Contains('\\')
            || url.Any(char.IsControl)
            || url.StartsWith("//", StringComparison.Ordinal))
            return "#";

        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return Schemes.Contains(uri.Scheme,
                StringComparer.OrdinalIgnoreCase) ? url : "#";

        // Relative: "/x", "#x", "?x", "./x", or "foo/bar" with
        // no ':' before the first '/', '?' or '#'.
        var end = url.IndexOfAny(['/', '?', '#']);
        var head = end < 0 ? url : url[..end];
        return head.Contains(':') ? "#" : url;
    }
}
```

`Allow` returns the URL when it is safe and `#` when it is not. It rejects backslashes and control characters, because
browsers read `\\evil.example` as `//evil.example`, and it rejects a leading `//` for the same reason. Absolute URLs
need an allowed scheme. A relative URL cannot contain a `:` before its first `/`, `?` or `#`, so `javascript:...` never
passes as "relative". Razor still encodes the value when you use it in an attribute, so use both.

For images, use the Contentful image URL with transform parameters, for example
`{post.HeroImageUrl}?w=800&fm=webp&q=80`. `w` sets the width, `fm=webp` the format and `q` the quality. Contentful
resizes on its CDN, so you ship small files.

## Sanity variant

Sanity returns whatever shape you ask for, so one GROQ query can fetch posts and their authors together. The `->`
operator follows a reference.

```text title="Sanity GROQ query"
*[_type == $type && defined(slug.current)]
  | order(publishedAt desc) {
  "slug": slug.current,
  title,
  summary,
  publishedAt,
  "authorName": author->name,
  "heroImageUrl": heroImage.asset->url
}
```

Send it with a GET to the live API, not the `apicdn` host. The CDN can serve cached results, which defeats a build that
should fail when the CMS is down.

```csharp title="Data/SanityPostLoader.cs" nocompile
var url = $"https://{projectId}.api.sanity.io" +
          $"/v2025-02-19/data/query/{dataset}" +
          $"?query={Uri.EscapeDataString(groq)}" +
          "&$type=" + Uri.EscapeDataString("\"post\"");
// The response is { "result": [ ... ] }.
```

Pass values as GROQ parameters, not by joining them into the query text. Each parameter is a URL parameter named `$name`
with a JSON-encoded value, so a string needs its quotes (`$type="post"`). An unquoted string returns 400. Use
`JsonSerializer.Serialize(value)` for values that come from config or content.

Add an `Authorization: Bearer <token>` header only if the dataset is private. Keep that token in user secrets and an
environment variable, like the Contentful one. Sanity Free returns `402` when it is over quota. Portable Text needs a
renderer of your own, which is out of scope here.

## Rebuild when content is published

The site only changes when you build. In Contentful (or Sanity), add a webhook for the publish and unpublish events and
point it at your host's build hook, or at the CI workflow that runs your export. Each publish then starts a build, which
refetches the content. Treat the build-hook URL as a secret: anyone who has it can start builds. Store it in the CMS
webhook settings or your CI secrets, and never commit it or print it in a log.

## Related

- <xref:content/loaders>
- <xref:content/build-environment>
- <xref:MSBuild.BevelPrebuildAlwaysRun>
- <xref:extensions/bevel-markdown/usage>
- <xref:extensions/bevel-editor>
- [.NET CMS alternatives and static sites](/blog/dotnet-cms-alternatives-static-sites/)
