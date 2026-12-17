---
title: Diagnostics
description: Every BEVELnnn build code, what it means and how to fix it.
order: 5
---

Build problems show up in your `dotnet build` output. Each line starts with the file, then the code:

```text
Data/Posts/BlogPost.cs(6,15): error BEVEL012: Duplicate dataset name 'Posts' declared by: BlogPost, NewsPost. Help: https://khalidabuhakmeh.github.io/bevel/reference/diagnostics/bevel012/
```

Bevel checks your whole data graph first and reports every problem together, before any loader runs. You fix them in one
pass.

Every message ends with a `Help:` link to the page for its code. You can also pick a code from the table. Each page
shows the message, what it means, and how to fix it.

<DiagnosticTable />

## Write your own codes

A processor that takes `BevelLoadContext` can report its own diagnostics. Use a code with letters, digits, `_` and `-`.
This site uses the `DOCS` prefix. Bevel adds help links only for `BEVELnnn` codes.
