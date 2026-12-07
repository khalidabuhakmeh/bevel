---
title: Embed Razor components in Markdown
description: Let Markdown pages place live Razor components with a one-line tag, checked at build time against an allow-list. Copy the pattern the Bevel docs use.
order: 8
since: "0.10"
---

This recipe shows how to let a Markdown page place a live Razor component. Write a tag alone on a line:

```markdown nocompile
<OptionsTable For="BevelOptions" />
```

The reader sees the real `OptionsTable` component, not the text. The options table on <xref:reference/options> is built this way.

> [!NOTE]
> This is not a Bevel package API. It is the pattern the Bevel docs site uses, and `ComponentRegistry` is that site's own code. You copy it into your site and change it as you like.

## Why an allow-list

Only names in the registry work. That gives you three things:

- A typo or unknown tag fails the build. It never ships as raw text.
- Parameters are typed and checked. A missing, repeated or unknown parameter, or a value outside its `OneOf` list, fails the build.
- Markdown authors cannot create arbitrary types.

## Set it up

You need a Bevel site that renders Markdown with Markdig and shows pages with Razor. The steps below follow the docs site, so you can compare each one with real code.

::: steps
### Copy the files
Copy these four files from [`docs/Bevel.Docs`](https://github.com/khalidabuhakmeh/bevel/tree/main/docs/Bevel.Docs):

- [`Data/Markdown/ComponentRegistry.cs`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/Data/Markdown/ComponentRegistry.cs), the allow-list.
- [`Data/Markdown/ComponentSegments.cs`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/Data/Markdown/ComponentSegments.cs), the build-time check and the split.
- [`Data/Markdown/PageSegment.cs`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/Data/Markdown/PageSegment.cs), the segment records.
- [`Components/Docs/PageBody.razor`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/Components/Docs/PageBody.razor), the render loop.

Keep the first three under `Data/`. The prebuild cannot see your Razor, which is why the registry holds type names as strings.

### Adapt the namespaces
Change `Bevel.Docs.Data.Markdown` and `Bevel.Docs.Data` to your own namespaces. In the registry, set `Ns` to the namespace of your components:

```csharp title="Data/Markdown/ComponentRegistry.cs" nocompile
private const string Ns = "MySite.Components.";
```

`ComponentSegments` also implements the docs site's `IDocsMarkdownExtension` and reports errors through its `DocsRenderContext`. Replace both with your own types. All it needs is a `Process(MarkdownDocument)` method and a way to report an error with a code, a message and a line.

### Hook it into your pipeline
`Process` must run after Markdig parses the page and before you render HTML. It edits the parsed document: each valid tag is replaced with a marker. The docs site runs every extension in `DocsMarkdown.Render`:

```csharp title="Data/Markdown/DocsMarkdown.cs" nocompile
var document = Markdig.Markdown.Parse(markdown, pipeline);
foreach (var extension in extensions)
    extension.Process(document, context);
var html = document.ToHtml(pipeline);
return new DocsRendered(
    ComponentSegments.StripMarkers(html), headings,
    ComponentSegments.Split(html, document), anchors);
```

`Split` cuts the HTML at the markers. `StripMarkers` gives plain HTML with the components dropped, for search and excerpts. If you render Markdown in a processor, call these from there. See <xref:recipes/markdown-extensions>.

### Store the segments on your page
Add a member to your page record to carry the result:

```csharp title="Data/DocPage.cs" nocompile
IReadOnlyList<PageSegment>? Segments = null,
```

The page processor fills it when it renders the body:

```csharp title="Data/DocsBuild.cs" nocompile
return page with
{
    BodyHtml = result.Html,
    Segments = result.Segments
};
```

### Render the body with PageBody
Replace the line that prints `BodyHtml` with `PageBody`:

```razor title="Components/DocArticle.razor" nocompile
<PageBody Page="Page" />
```

A page with no components has one HTML segment, so the output is the same as before. If you use a plain `MarkupString` for the HTML, swap `BevelHtml` in `PageBody` for it.

### Register your first component
Write the Razor component. Give it a `[Parameter]` for each value:

```razor title="Components/Docs/Since.razor" nocompile
<span class="badge">Since @Version</span>

@code {
    [Parameter, EditorRequired]
    public string Version { get; set; } = "";
}
```

Then add an entry to `ComponentRegistry.All`. The name is what authors write, and the type name is the component's full name:

```csharp title="Data/Markdown/ComponentRegistry.cs" nocompile
new("Since", Ns + "Since",
    [new("Version", ComponentParamType.String, true)]),
```

### Use it and build
Put the tag alone on a line in any page, outside a code fence:

```markdown nocompile
<Since Version="0.10" />
```

Run `dotnet build`. A mistake fails the build with the file and line:

```text
DOCS030: Unknown component '<Sinse>'. Allowed: Since, ...
DOCS031: <Since> is missing the required parameter 'Version'.
DOCS032: Malformed component tag '<Since Version="0.10">'. ...
```
:::

The three codes are `DOCS030` (unknown tag), `DOCS031` (bad or missing parameter) and `DOCS032` (malformed tag). You can rename them to fit your own scheme.

## How it works

```text
page.md
  -> ComponentSegments.Process  checks each tag, swaps in a marker
  -> HTML with markers          <!--docs:component:0-->
  -> ComponentSegments.Split    [html][component][html]
  -> DocPage.Segments           stored on the page record
  -> PageBody.razor             renders each segment
```

Only a block-level PascalCase tag on its own line counts. A tag in a code fence or in the middle of a paragraph stays as text. The marker keeps the name and raw string values in a list on the document, and `Split` turns the list into `PageSegment` records. Each is either HTML or a component with its values.

`PageBody` walks the list. HTML goes out as it is. A component is found by name and rendered in place:

```razor title="Components/Docs/PageBody.razor" nocompile
@foreach (var segment in segments)
{
  @if (segment.Component is { } name
       && ComponentRegistry.Find(name) is { } spec
       && Resolve(spec) is { } type)
  {
    <DynamicComponent Type="type"
        Parameters="@ParametersOf(spec, segment)"/>
  }
  else if (segment.Html is { } html)
  {
    <BevelHtml Html="@html" />
  }
}
```

The type is a string because `Data/` cannot reference Razor types. So `Resolve` turns the name into a `Type` at render time, with `typeof(PageBody).Assembly.GetType(spec.TypeName)`, and only for names the registry knows. `ParametersOf` turns each string into the `int` or `bool` the registry declares.

## Add another component

1. Create the Razor file. Give it one `[Parameter]` for each value.
2. Add an entry to `ComponentRegistry.All`. Match the type name and the parameter names.
3. Mark required parameters, and use `OneOf` when only a few values make sense.
4. Use it in a page and run `dotnet build`. A mistake shows up as a `DOCS03x` error.
5. If the component has rules of its own, add a case to a test like [`ComponentSegmentsTests`](https://github.com/khalidabuhakmeh/bevel/blob/main/tests/Bevel.Docs.Tests/ComponentSegmentsTests.cs).

> [!NOTE]
> **Why it works this way.** The tags are checked while the site builds, so a bad one fails `dotnet build` and not a reader. The check lives in data code, and only the last step touches Razor.

## Related

- <xref:recipes/markdown-extensions>
- <xref:recipes/docs-site>, a real site that uses this pattern.
- <xref:extensions/bevel-markdown/components>
