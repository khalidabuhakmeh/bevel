---
title: Highlight code
description: Highlight code in the browser with MicroLighter and add your own grammar, such as Razor, to any Bevel site.
order: 6
since: "0.1"
---

Bevel leaves code highlighting to you. Add this script to your layout for browser-side highlighting that keeps the
exported HTML clean.

```razor title="Components/Layout/MainLayout.razor" nocompile
<script type="module">
  import {highlightAll}
      from "@Links.Asset("/vendor/microlighter/index.js")";

  highlightAll({selector: "pre code[class*=language-]"});
</script>
```

Bevel does not highlight code. You choose how. This site
uses [MicroLighter](https://github.com/davatron5000/microlighter), which highlights in the browser with the CSS Custom
Highlight API. It adds no `<span>` tags, so the exported HTML stays small and clean.

Where the browser does not support the API, the code stays plain text. It is still readable.

<Screenshot Src="/img/recipes/syntax-highlighting-light.png" Dark="/img/recipes/syntax-highlighting-dark.png" Alt="Rendered Bevel documentation code block showing Razor syntax highlighting applied in the browser by MicroLighter with the Copy button in Light and Dark themes." Caption="MicroLighter highlights exported code blocks in the browser without bloating HTML." />

## How this site does it

The build writes a fixed shape of HTML for every code block. A small script finds those blocks and highlights them.

```html title="Rendered HTML"
<figure class="code-block" data-lang="csharp">
    <figcaption class="code-block__header">
        <span class="code-block__title">Program.cs</span>
        <span class="code-block__lang">csharp</span>
    </figcaption>
    <pre class="code-block__pre">
    <code class="language-csharp">…escaped code…</code>
  </pre>
</figure>
```

The `language-*` class on `<code>` tells MicroLighter which grammar to use. The script that does this is [`code-blocks.js`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/wwwroot/js/code-blocks.js). It also adds line numbers, highlighted lines, diff markers, and a copy button.

## Use MicroLighter on your site

Three steps add the same highlighter this site uses: copy the files, add a theme, run it.

::: steps

### Copy the files

Copy MicroLighter into `wwwroot/vendor/microlighter/`. This site vendors version 2.2.0 from the npm package and lists every change it made in [`VENDORED.md`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/wwwroot/vendor/microlighter/VENDORED.md). Keep the `LICENSE` file with the code.

### Add a theme

Style the highlight names with the CSS Custom Highlight API. This site does it in `wwwroot/css/code-theme.css`.

```css title="wwwroot/css/code-theme.css"
::highlight(keyword) {
    color: #d73a49;
}

::highlight(string) {
    color: #032f62;
}

::highlight(comment) {
    color: #6a737d;
}
```

### Run it

Load it as a module from your layout, and call `highlightAll` after the page loads.

```razor title="Components/Layout/MainLayout.razor" nocompile
<link rel="stylesheet" href="@Links.Asset("/css/code-theme.css")" />
<script type="module" src="@Links.Asset("/js/code.js")"></script>
```

```javascript title="wwwroot/js/code.js"
import {highlightAll} from "../vendor/microlighter/index.js";

highlightAll({
    selector: "pre code[class*=language-]",
    languageAliases: {
        cs: "csharp",
        cshtml: "razor",
        csproj: "xml",
        yml: "yaml",
        sh: "bash"
    },
});
```

:::

## Add a Razor grammar

MicroLighter has grammars for many languages, but upstream ships none for Razor or XML. This site added both by dropping
a file into `grammars/`.

A grammar is a JavaScript module that exports a TextMate-style description. Its shape is:

```javascript title="wwwroot/vendor/microlighter/grammars/razor.js"
export default {
    scopeName: "text.aspnetcorerazor",
    dependencies: ["csharp", "html"],
    patterns: [
        {include: "#transitions"},
        {include: "#directives"},
        {include: "#code-block"},
        {include: "text.html.basic"}
    ],
    repository: {
        directives: {
            begin: "(@)(page|inject|using|layout)\\b(?!\\s*\\()",
            end: "$",
            beginCaptures: {
                1: {name: "keyword.control.cshtml.transition"},
                2: {name: "keyword.control.razor.directive"}
            },
            patterns: [{include: "source.cs"}]
        },
        // ...
    }
};
```

::: steps

### Name the grammar file

MicroLighter loads `grammars/<name>.js` on demand. Name the file after the language: `razor.js`.

### Declare what it embeds

List other grammars in `dependencies`. Razor embeds C# and HTML, so it names `csharp` and `html`. Use
`{ include: "source.cs" }` where C# belongs.

### Write rules with JavaScript regular expressions

Use `begin` and `end` for blocks, and `match` for single tokens. Each `name` becomes a highlight scope your theme can
color. MicroLighter's tokenizer takes JavaScript regular expressions only. It has no injections and no patterns inside
captures. For matching braces, use a rule that includes itself.

### Register the aliases

Map the names people write to your grammar: `razor` and `cshtml` both point at `razor`. If a grammar loads another
through a scope name like `source.cs`, MicroLighter looks for a module named `cs`, so also add `cs: "csharp"`.
:::

The full file is [`razor.js`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/wwwroot/vendor/microlighter/grammars/razor.js). A page of test cases lives in `docs/Bevel.Docs/dev/grammar-tests.html`, served at `/dev/` under `dotnet watch`.

> [!IMPORTANT]
> The Razor grammar's scopes and rule names come from the MIT-licensed grammar in `dotnet/vscode-csharp`, and the XML
> grammar is a port of VS Code's. If you copy them, keep the notices. They are in
> [`THIRD-PARTY-NOTICES.md`](https://github.com/khalidabuhakmeh/bevel/blob/main/THIRD-PARTY-NOTICES.md).

## Choose a different highlighter

You can highlight at build time instead. Run your own Markdig renderer or a processor that emits highlighted HTML, and
skip the script. The cost is bigger HTML. See <xref:recipes/markdown-extensions> for where such a step would go.

## Related

- <xref:recipes/docs-site>
- <xref:recipes/markdown-extensions>
