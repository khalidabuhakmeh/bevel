---
title: Internals
description: How Bevel orders datasets into layers, breaks ties with LoadOrder, and stores each dataset as an embedded resource.
order: 6
label: Advanced
labelTone: neutral
---

You rarely need this page. Read it when you debug a build, or when you want to know what Bevel writes into `obj/`.

```text title="Build output"
data graph: [Authors, Site] -> [Posts] -> [Posts.Tags] -> [Metrics]
```

## Layers and load order

Bevel builds a graph of every dataset, with edges from `[DependsOn]` and `[Reference]`. It validates the graph, then runs datasets in layers. The build prints the result, as above.

`LoadOrder` only breaks ties inside a layer. Set it with the `[LoadOrder]` attribute on a custom loader, or the `LoadOrder` property of `[DataSource]`. It never moves a dataset ahead of one it depends on. See <xref:reference/attributes#loadorder>.

## Embedded resources

Bevel stores each dataset as a UTF-8 JSON file, embedded in the assembly as a resource:

```text title="Resource name"
Bevel.Data.<Namespace>.<Dataset>.<hash>.json
```

The file is written to `obj/.../Bevel/data/` during the <xref:get-started/how-bevel-works> step. Bevel reads it once, on first use, through a source-generated `System.Text.Json` context. The generated C# stays small however much content you have. Bevel serializes every dataset and reads it back during the build to make sure nothing is lost.

## Related

- <xref:get-started/how-bevel-works>
- <xref:content/datasets>
- <xref:reference/diagnostics>
