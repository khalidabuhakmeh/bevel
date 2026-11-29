// BEVEL: local grammar (not part of upstream MicroLighter).
// Purpose-built Razor / Blazor grammar. Derived in scope and rule vocabulary from
// dotnet/vscode-csharp src/razor/syntaxes/aspnetcorerazor.tmLanguage.yml (MIT,
// (c) .NET Foundation and Contributors). Rewritten for MicroLighter's tokenizer:
// JS-RegExp only, no injections, no patterns inside captures, brace matching via
// self-including begin/end rules. Embeds source.cs (csharp) and text.html.basic (html).
// Aliases (see grammar-dependencies.js): razor, cshtml.
"use strict";
const kw = { name: "keyword.control.cshtml.transition" };
const punct = { name: "punctuation.definition.tag.razor" };
const CS = { include: "source.cs" };
const DIRECTIVES = "page|inject|using|layout|attribute|implements|inherits|rendermode|namespace|typeparam|model|preservewhitespace|addTagHelper|removeTagHelper";
const BLOCKS = "if|foreach|for|while|switch|using|lock|try|do";

// Opening `<tag` rules: component (PascalCase / dotted) and plain html (script/style left to html grammar).
const tag = guard => [
  { begin: guard + "(<)(/?)([A-Z][\\w.]*)", end: "(/?>)", beginCaptures: { 1: punct, 2: punct, 3: { name: "entity.name.type.component.razor" } }, endCaptures: { 1: punct }, patterns: [{ include: "#tag-attributes" }] },
  { begin: guard + "(<)(/?)(?!(?:script|style)\\b)([a-z][\\w:-]*)", end: "(/?>)", beginCaptures: { 1: punct, 2: punct, 3: { name: "entity.name.tag.html" } }, endCaptures: { 1: punct }, patterns: [{ include: "#tag-attributes" }] }
];

export default {
  scopeName: "text.aspnetcorerazor",
  dependencies: ["csharp", "html"],
  patterns: [
    { include: "#transitions" },
    { include: "#directives" },
    { include: "#code-block" },
    { include: "#statement-block" },
    { include: "#control-block" },
    { include: "#implicit" },
    ...tag(""),
    { include: "text.html.basic" }
  ],
  repository: {
    // @* comment *@, @@ escape, emails (must not transition), @( explicit )
    transitions: {
      patterns: [
        { begin: "@\\*", end: "\\*@", name: "comment.block.razor" },
        { match: "@@", name: "constant.character.escape.razor" },
        { match: "[A-Za-z0-9._%+-]+@[A-Za-z0-9-]+(?:\\.[A-Za-z0-9-]+)+" },
        { begin: "(@)(\\()", end: "(\\))", beginCaptures: { 1: kw, 2: { name: "punctuation.section.razor" } }, endCaptures: { 1: { name: "punctuation.section.razor" } }, patterns: [{ include: "#parens" }, CS] }
      ]
    },
    // @page "/x", @inject ISiteData Site, @using Foo.Bar (but not the `@using (...)` statement)
    directives: {
      begin: "(@)(" + DIRECTIVES + ")\\b(?!\\s*\\()", end: "$",
      beginCaptures: { 1: kw, 2: { name: "keyword.control.razor.directive" } },
      patterns: [CS]
    },
    // @code { ... } and @functions { ... }: plain C# with brace matching
    "code-block": {
      begin: "(@)(code|functions)\\s*(\\{)", end: "(\\})",
      beginCaptures: { 1: kw, 2: { name: "keyword.control.razor.directive" }, 3: { name: "punctuation.section.razor" } },
      endCaptures: { 1: { name: "punctuation.section.razor" } },
      patterns: [{ include: "#cs-braces" }, CS]
    },
    "cs-braces": { begin: "\\{", end: "\\}", patterns: [{ include: "#cs-braces" }, CS] },
    parens: { begin: "\\(", end: "\\)", patterns: [{ include: "#parens" }, CS] },
    // @{ ... } statement block (C# with markup)
    "statement-block": {
      begin: "(@)(\\{)", end: "(\\})",
      beginCaptures: { 1: kw, 2: { name: "punctuation.section.razor" } },
      endCaptures: { 1: { name: "punctuation.section.razor" } },
      patterns: [{ include: "#body" }]
    },
    // @if (...) { ... } else { ... }, @foreach, @for, @while, @switch, @using (...), @lock, @try
    // Ends right after the closing brace unless an else/catch/finally continues the chain.
    "control-block": {
      begin: "(@)(" + BLOCKS + ")\\b", end: "(?<=\\})(?!\\s*(?:else|catch|finally)\\b)",
      beginCaptures: { 1: kw, 2: { name: "keyword.control.razor" } },
      patterns: [{ include: "#parens" }, { include: "#block" }, CS]
    },
    block: { begin: "\\{", end: "\\}", patterns: [{ include: "#body" }] },
    // Inside a block: markup + razor transitions + C#
    body: {
      patterns: [
        { include: "#transitions" },
        { include: "#control-block" },
        { include: "#implicit" },
        { begin: "(@:)", end: "$", beginCaptures: { 1: kw }, patterns: [{ include: "#transitions" }, { include: "#implicit" }, ...tag("(?<![\\w>)\\]])")] },
        ...tag("(?<![\\w>)\\]])"),
        { include: "#block" },
        CS
      ]
    },
    // @Model.Name, @item.Title.Length
    implicit: { match: "(@)([A-Za-z_]\\w*(?:\\.[A-Za-z_]\\w*)*)", captures: { 1: kw, 2: { name: "variable.other.razor" } } },
    // Attributes on html and component tags, including @bind / @onclick directive attributes
    "tag-attributes": {
      patterns: [
        { begin: "(@)([A-Za-z][\\w:.-]*)\\s*=\\s*([\"'])", end: "\\3", beginCaptures: { 1: kw, 2: { name: "entity.other.attribute-name" }, 3: { name: "punctuation.definition.string.begin" } }, endCaptures: { 0: { name: "punctuation.definition.string.end" } }, patterns: [CS] },
        { begin: "([A-Za-z_:][\\w:.-]*)\\s*=\\s*([\"'])", end: "\\2", beginCaptures: { 1: { name: "entity.other.attribute-name" }, 2: { name: "punctuation.definition.string.begin" } }, endCaptures: { 0: { name: "punctuation.definition.string.end" } }, contentName: "string.quoted.attribute-value", patterns: [{ include: "#transitions" }, { include: "#implicit" }] },
        { match: "(@)([A-Za-z][\\w:.-]*)(?=\\s|/?>|$)", captures: { 1: kw, 2: { name: "entity.other.attribute-name" } } },
        { match: "([A-Za-z_:][\\w:.-]*)(?=\\s|/?>|$)", captures: { 1: { name: "entity.other.attribute-name" } } }
      ]
    }
  }
};
