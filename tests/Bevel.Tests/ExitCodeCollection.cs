using Xunit;

namespace Bevel.Tests;

/// <summary>
/// Tests that read or write the process-wide <see cref="Environment.ExitCode"/> share this collection so they never run in
/// parallel: one test restoring the previous exit code in a <c>finally</c> would otherwise race another test's assertion.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ExitCodeCollection
{
    /// <summary>The collection name.</summary>
    public const string Name = "Process exit code";
}
