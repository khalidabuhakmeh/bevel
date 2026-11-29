// BEVEL: local grammar (not part of upstream MicroLighter).
// Ported from VS Code's text.xml grammar (MIT, (c) Microsoft; itself converted from
// atom/language-xml). Changes: dropped JSP/`<% %>` embeds (source.java), dropped the
// `<%-- --%>` comment and the "bad comment" rule, dropped the no-content-tag rule
// (the generic tag rule colors it identically). Regexes are JS-RegExp native.
// Aliases (see grammar-dependencies.js): xml, csproj, msbuild, props, targets, slnx.
"use strict";
const punct = { name: "punctuation.definition.tag.xml" };
const entityRef = {
  match: "(&)([:a-zA-Z_][:a-zA-Z0-9_.-]*|#[0-9]+|#x[0-9a-fA-F]+)(;)",
  captures: { 1: { name: "punctuation.definition.constant.xml" }, 2: { name: "constant.character.entity.xml" }, 3: { name: "punctuation.definition.constant.xml" } }
};
const quoted = (q, name) => ({
  begin: q, end: q, name,
  beginCaptures: { 0: { name: "punctuation.definition.string.begin.xml" } },
  endCaptures: { 0: { name: "punctuation.definition.string.end.xml" } },
  patterns: [{ include: "#entity" }, { include: "#bare-ampersand" }]
});

export default {
  scopeName: "text.xml",
  patterns: [
    {
      // <?xml version="1.0"?>
      begin: "(<\\?)\\s*([-_a-zA-Z0-9]+)", end: "(\\?>)",
      beginCaptures: { 1: punct, 2: { name: "entity.name.tag.xml" } },
      endCaptures: { 1: punct },
      patterns: [{ match: " ([a-zA-Z-]+)", captures: { 1: { name: "entity.other.attribute-name.xml" } } }, { include: "#dq" }, { include: "#sq" }]
    },
    {
      // <!DOCTYPE root [ ... ]>
      begin: "(<!)(DOCTYPE)\\s+([:a-zA-Z_][:a-zA-Z0-9_.-]*)", end: "\\s*(>)",
      beginCaptures: { 1: punct, 2: { name: "keyword.other.doctype.xml" }, 3: { name: "variable.language.documentroot.xml" } },
      endCaptures: { 1: punct },
      patterns: [{ include: "#internalSubset" }]
    },
    { include: "#comments" },
    {
      // <Tag attr="v"> </Tag> <ns:Tag />
      begin: "(</?)(?:([-\\w.]+)(:))?([-\\w.:]+)", end: "(/?>)",
      beginCaptures: { 1: punct, 2: { name: "entity.name.tag.namespace.xml" }, 3: { name: "punctuation.separator.namespace.xml" }, 4: { name: "entity.name.tag.localname.xml" } },
      endCaptures: { 1: punct },
      patterns: [{ include: "#tagStuff" }]
    },
    { include: "#entity" },
    { include: "#bare-ampersand" },
    {
      begin: "<!\\[CDATA\\[", end: "\\]\\]>", name: "string.unquoted.cdata.xml",
      beginCaptures: { 0: { name: "punctuation.definition.string.begin.xml" } },
      endCaptures: { 0: { name: "punctuation.definition.string.end.xml" } }
    }
  ],
  repository: {
    comments: { begin: "<!--", end: "-->", name: "comment.block.xml", beginCaptures: { 0: { name: "punctuation.definition.comment.xml" } } },
    entity: entityRef,
    "bare-ampersand": { match: "&", name: "invalid.illegal.bad-ampersand.xml" },
    dq: quoted('"', "string.quoted.double.xml"),
    sq: quoted("'", "string.quoted.single.xml"),
    tagStuff: {
      patterns: [
        {
          match: "(?:^|\\s+)(?:([-\\w.]+)(:))?([-\\w.:]+)\\s*=",
          captures: { 1: { name: "entity.other.attribute-name.namespace.xml" }, 2: { name: "punctuation.separator.namespace.xml" }, 3: { name: "entity.other.attribute-name.localname.xml" } }
        },
        { include: "#dq" },
        { include: "#sq" }
      ]
    },
    internalSubset: {
      begin: "(\\[)", end: "(\\])", name: "meta.internalsubset.xml",
      beginCaptures: { 1: { name: "punctuation.definition.constant.xml" } },
      endCaptures: { 1: { name: "punctuation.definition.constant.xml" } },
      patterns: [
        {
          begin: "(<!)(ENTITY)\\s+(%\\s+)?([:a-zA-Z_][:a-zA-Z0-9_.-]*)(\\s+(?:SYSTEM|PUBLIC)\\s+)?", end: "(>)",
          beginCaptures: { 1: punct, 2: { name: "keyword.other.entity.xml" }, 3: { name: "punctuation.definition.entity.xml" }, 4: { name: "variable.language.entity.xml" }, 5: { name: "keyword.other.entitytype.xml" } },
          endCaptures: { 1: punct },
          patterns: [{ include: "#dq" }, { include: "#sq" }]
        },
        {
          match: "(%)([:a-zA-Z_][:a-zA-Z0-9_.-]*)(;)",
          captures: { 1: { name: "punctuation.definition.constant.xml" }, 2: { name: "constant.character.parameter-entity.xml" }, 3: { name: "punctuation.definition.constant.xml" } }
        },
        { include: "#comments" }
      ]
    }
  }
};
