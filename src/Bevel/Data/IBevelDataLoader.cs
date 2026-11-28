namespace Bevel;

/// <summary>
///     Non-generic contract for a prebuild data loader executed by Bevel before main compilation.
/// </summary>
public interface IBevelDataLoader
{
    /// <summary>
    ///     Logical dataset name exposed on the generated site data interface and class (e.g. <c>Posts</c>).
    /// </summary>
    string Name { get; }

    /// <summary>
    ///     CLR type of the loaded dataset.
    /// </summary>
    Type DataType { get; }

    /// <summary>
    ///     Executes data retrieval and returns the dataset value.
    /// </summary>
    Task<object?> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default);
}

/// <summary>
///     Strongly-typed prebuild data loader executed by Bevel before main compilation.
/// </summary>
/// <typeparam name="T">Type of the dataset produced by this loader.</typeparam>
public interface IBevelDataLoader<T> : IBevelDataLoader
{
    Type IBevelDataLoader.DataType => typeof(T);

    async Task<object?> IBevelDataLoader.LoadAsync(BevelLoadContext context, CancellationToken cancellationToken)
    {
        return await LoadAsync(context, cancellationToken);
    }

    /// <summary>
    ///     Executes data retrieval and returns the strongly-typed dataset.
    /// </summary>
    new Task<T> LoadAsync(BevelLoadContext context, CancellationToken cancellationToken = default);
}
