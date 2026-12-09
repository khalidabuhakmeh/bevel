namespace Bevel;

/// <summary>
///     The dataset a <see cref="BevelLoadContext" /> is loading, available as
///     <see cref="BevelLoadContext.CurrentDataset" /> to processors.
/// </summary>
/// <param name="Name">The dataset name.</param>
/// <param name="SourcePath">The path declared on the data source, before resolution.</param>
/// <param name="SourceBase">
///     Absolute directory that item <c>SourcePath</c> values are relative to: the dataset directory for Markdown
///     directories and file patterns, the content root for single files.
/// </param>
public sealed record BevelDatasetInfo(string Name, string SourcePath, string SourceBase);
