namespace Strop;

/// <summary>
///     Non-generic contract for a prebuild data loader executed by Strop before main compilation.
/// </summary>
public interface IStropDataLoader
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
    Task<object?> LoadAsync(StropLoadContext context, CancellationToken cancellationToken = default);
}

/// <summary>
///     Strongly-typed prebuild data loader executed by Strop before main compilation.
/// </summary>
/// <typeparam name="T">Type of the dataset produced by this loader.</typeparam>
public interface IStropDataLoader<T> : IStropDataLoader
{
    Type IStropDataLoader.DataType => typeof(T);

    async Task<object?> IStropDataLoader.LoadAsync(StropLoadContext context, CancellationToken cancellationToken)
    {
        return await LoadAsync(context, cancellationToken);
    }

    /// <summary>
    ///     Executes data retrieval and returns the strongly-typed dataset.
    /// </summary>
    new Task<T> LoadAsync(StropLoadContext context, CancellationToken cancellationToken = default);
}
