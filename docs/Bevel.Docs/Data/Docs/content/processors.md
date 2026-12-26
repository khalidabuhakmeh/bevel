---
title: Processors
seoTitle: "Build-time data processors in Bevel"
description: Compute values at build time with member, record, and whole-dataset processors, and report warnings and errors with file and line.
order: 9
since: "0.1"
---

A processor transforms content at build time, such as computing a word count from raw Markdown.

```csharp title="Data/Posts/WordCounter.cs"
public sealed class WordCounter : IProcessor<string, int>
{
    public int Process(string text)
        => text.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries).Length;
}

public sealed record BlogPost(
    string Slug,
    string RawMarkdown,
    [Process<WordCounter>(nameof(RawMarkdown))] int WordCount = 0);
```

## Choose the right processor

Bevel core ships no built-in processors so you choose the libraries you need (for Markdown rendering and excerpts, see <xref:extensions/bevel-markdown/processors>). Pick the smallest scope that fits the task:

| Form | Use when | Declared as | Implements |
| --- | --- | --- | --- |
| Member | You derive one field from another field. | `[Process<T>(nameof(Source))]` on a property or parameter | `IProcessor<TSource, TResult>` |
| Record | You update several fields at once or drop items (like drafts). | `[Process<T>]` on the item type (repeatable, ordered) | `IProcessor<TItem>` |
| Whole dataset :since[0.3] | You need cross-item data (prev/next links, repo checks). | `[PostProcess<T>]` on the item type (repeatable, ordered) | `IDatasetProcessor<TItem>` |

For data that does not start from dataset files (APIs, databases), use a <xref:content/loaders> instead.

```csharp title="IProcessor.cs" nocompile
public interface IProcessor<in TSource, TResult>
{
    TResult Process(TSource source);
}

public interface IProcessor<TItem>
{
    ProcessResult<TItem> Process(TItem item);
}
```

## Process several members at once

Put `[Process<T>]` on the record and implement `IProcessor<TItem>`. Return an updated copy with a `with` expression, or return `ProcessResult.Remove` to drop the item:

```csharp title="Data/Posts/PostStats.cs"
[DataSource("Posts", "./*.md", OrderBy = "Date desc, Title")]
[Process<PostStats>]
public sealed record BlogPost(
    string Slug,
    string Title,
    DateOnly Date,
    string RawMarkdown,
    int WordCount = 0,
    int ReadingMinutes = 0);

public sealed class PostStats : IProcessor<BlogPost>
{
    public ProcessResult<BlogPost> Process(BlogPost post)
    {
        var words = post.RawMarkdown.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries).Length;
        return post with
        {
            WordCount = words,
            ReadingMinutes = Math.Max(1, words / 200)
        };
    }
}
```

> [!TIP]
> Word count, reading time, excerpts and headings from Markdown are ready-made in <xref:extensions/bevel-markdown>. See <xref:extensions/bevel-markdown/processors>.

Both `TItem` and `ProcessResult.Remove` convert implicitly to `ProcessResult<TItem>`. To hide drafts or remove items conditionally, see <xref:content/drafts>.

## Execution order

<Screenshot Src="/img/content/data-pipeline-light.png" Dark="/img/content/data-pipeline-dark.png" Alt="Six-stage build pipeline diagram: discover Data/ folders and IBevelDataLoader implementations, bind records with non-null checks, execute ordered processors, run OrderBy and [Unique], resolve [Reference] and [GroupBy], and emit typed ISiteData." Caption="Build-time data pipeline order from folder discovery to typed ISiteData." />

1. Bevel binds the file.
2. Member processors run.
3. Record processors run (lowest `Order` first, then the order you wrote them).
4. :since[0.3] Dataset processors (`[PostProcess<T>]`) run, once per dataset.
5. `OrderBy`, `[Unique]`, references, groups and later datasets run. All of them see the processed values.

## Rules

- A processed value replaces whatever the file or front matter says. There is no error.
- A processor can take constructor dependencies from your <xref:content/loaders#build-time-services>. Its type must live under `Data/` or in a package your project references. `IDisposable` and `IAsyncDisposable` processors are disposed after the dataset loads.
- Processors are synchronous. One that throws, or a record processor that returns `null` (or a result holding `null`), fails the build ([[BEVEL085]]).
- Processors work for JSON, YAML, XML and Markdown datasets, lists and single objects (except removal, [[BEVEL093]]).
- A member processor cannot read another processed member, and cannot read itself. A member cannot have both `[Reference]` and `[Process]`.
- After all processors run, a non-nullable reference member that is still `null` fails with [[BEVEL092]].
- Output is embedded in the generated code, like any dataset. A processor cannot use `ISiteLinks`. If a value needs links, or you would rather not store it, compute it in your component.

Processor diagnostics are [[BEVEL081]] to [[BEVEL088]] and [[BEVEL093]].

## Report problems with file and line :since[0.3]

Take `BevelLoadContext` in a record or dataset processor constructor so you have the item's `SourcePath`. Report warnings and errors with your own code prefix:

```csharp title="Data/Docs/DescriptionCheck.cs"
public sealed class DescriptionCheck(BevelLoadContext ctx)
    : IProcessor<DocPage>
{
    public ProcessResult<DocPage> Process(DocPage page)
    {
        if (page.Description.Length > 160)
            ctx.ReportWarning(
                "DOC001",
                "Description is longer than 160 characters.",
                page.SourcePath,
                line: 3);
        return page;
    }
}
```

`ReportWarning`, `ReportError` and `Report(BevelSeverity, ...)` take a `code`, a `message`, and an optional `file`, `line` and `column`.

- Messages print as `path(line,col): warning CODE: message`, so `dotnet build` and your IDE show them.
- An error fails the build after all datasets have loaded. One run lists every problem.
- Codes use letters, digits, `_` and `-`. Use your own prefix so they never clash with `BEVELnnn`.
- `file` is relative to the content root, or starts with `@/` for the repo root.
- Warnings appear when the prebuild runs. An up-to-date incremental build skips the step and does not repeat them.

## Read files from the repo :since[0.3]

A processor can read files outside its content root. Bevel tracks them as build inputs so edits rerun the prebuild:

```csharp title="Data/Docs/SampleLoader.cs"
public sealed class SampleLoader(BevelLoadContext ctx)
    : IProcessor<DocPage>
{
    public ProcessResult<DocPage> Process(DocPage page)
    {
        var sample = ctx.ReadAllText("@/samples/App/Program.cs");
        return page with { CodeSample = sample };
    }
}
```

- `ctx.RepoRootPath` is the nearest parent directory with `.git`, else with a `.sln`/`.slnx`, else the content root. Set `Bevel:RepoRoot` in configuration to override it.
- `ctx.ResolvePath("@/samples/App/Program.cs")` resolves against the repo root. Other relative paths use the content root. `ctx.ResolveRepoPath(path)` is the repo-only form.
- `ctx.CurrentDataset` is the dataset being loaded (`Name`, `SourcePath`, `SourceBase`), and `ctx.ResolveSourcePath(item.SourcePath)` turns an item's `SourcePath` into an absolute path. Bevel.Git uses it (<xref:extensions/bevel-git>).
- `ctx.ReadAllText(path)`, `ctx.ReadTextAsync(path)` and `ctx.FileExists(path)` read through the context and register the file as a build input. Changing it (or creating a missing one) reruns the prebuild.
- If you read a file yourself, call `ctx.RegisterInputFile(path)`.

## Process a whole dataset :since[0.3]

`[PostProcess<T>]` runs an `IDatasetProcessor<TItem>` once, after every item is bound and processed. Use it for previous and next links, navigation, cross-references and link checks. The processor returns the updated item sequence (replaced, filtered, or reordered) before `OrderBy`, `[Unique]`, and groups run.

```csharp title="Data/Docs/PageNav.cs"
[DataSource("Pages", "Data/Docs/**/*.md")]
[DependsOn("Releases")]     // loaded first
[PostProcess<PageNav>]
public sealed record Page(
    string Slug,
    string Title,
    string? Prev = null,
    string? Next = null);

public sealed class PageNav(BevelLoadContext ctx)
    : IDatasetProcessor<Page>
{
    public IReadOnlyList<Page> Process(IReadOnlyList<Page> items)
    {
        var releases = ctx.Get<IReadOnlyList<Release>>("Releases");
        if (releases.Count == 0)
            ctx.ReportWarning("DOC010", "No releases found.");
        return items
            .Select((p, i) => p with
            {
                Prev = i > 0 ? items[i - 1].Slug : null,
                Next = i + 1 < items.Count
                    ? items[i + 1].Slug
                    : null,
            })
            .ToList();
    }
}
```

- `[PostProcess<T>]` is repeatable. `Order` runs lower first.
- `[DependsOn]` works on `[DataSource]` item types. Read a dependency with `ctx.Get<T>("Name")`.
- A single-object dataset fails with [[BEVEL097]]. A processor that throws or returns `null` fails with [[BEVEL097]] too. An invalid processor type fails with [[BEVEL096]].

> [!TIP]
> **See it in the wild.** This docs site uses all of the above. `DocsBuild` is one `IDatasetProcessor<DocPage>` that reads Markdown snippets from the repo with `ctx.ReadAllText`, reports `DOCS###` errors with file and line, and computes previous and next links. See [`DocsBuild.cs`](https://github.com/khalidabuhakmeh/bevel/blob/main/docs/Bevel.Docs/Data/DocsBuild.cs) and the [`Markdown` folder](https://github.com/khalidabuhakmeh/bevel/tree/main/docs/Bevel.Docs/Data/Markdown).

## Related

- <xref:content/drafts>
- <xref:content/loaders>
- <xref:content/markdown>
