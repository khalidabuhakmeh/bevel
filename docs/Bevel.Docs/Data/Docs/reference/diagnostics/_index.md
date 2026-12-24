---
title: Diagnostics
description: Every BEVELnnn build code, what it means and how to fix it.
order: 8
---

Build problems show up in your `dotnet build` output. Each line starts with the file, then the code:

```text
Data/Posts/BlogPost.cs(6,15): error BEVEL012: Duplicate dataset name 'Posts' declared by: BlogPost, NewsPost. Help: https://getbevel.dev/reference/diagnostics/bevel012/
```

Bevel checks your whole data graph first and reports every problem together, before any loader runs. You fix them in one
pass.

Every message ends with a `Help:` link to the page for its code. You can also pick a code from the table. Each page
shows the message, what it means, and how to fix it.

<DiagnosticTable />

## Write your own codes

A processor taking `BevelLoadContext` can report custom diagnostics with letters, digits, `_`, and `-` (this docs site uses `DOCS###`). Help links are added only for `BEVELnnn` codes:

```csharp title="Data/TitleCheck.cs" nocompile
ctx.ReportError(
    "DOC002",
    "Title cannot be empty.",
    page.SourcePath,
    line: 2);
```

See <xref:content/processors#report-problems-with-file-and-line> for the full example.

## Related

- <xref:help/troubleshooting>
- <xref:content/processors>
- <xref:reference/internals>
