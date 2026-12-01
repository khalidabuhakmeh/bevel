using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Bevel;

/// <summary>
///     Base of <see cref="ProcessAttribute{TProcessor}" />. Not used directly.
/// </summary>
[AttributeUsage(
    AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Struct,
    AllowMultiple = true, Inherited = false)]
public abstract class ProcessAttributeBase : Attribute
{
    private protected ProcessAttributeBase(string? source)
    {
        Source = source;
    }

    /// <summary>Name of the member of the same item that is handed to the processor; null on a type-level processor.</summary>
    public string? Source { get; }

    /// <summary>
    ///     Type-level processors only: lower values run first. Processors with equal values run in the order the
    ///     attributes appear in the source file.
    /// </summary>
    public int Order { get; set; }

    internal abstract Type ProcessorType { get; }
}

/// <summary>
///     Computes a member at build time from another member of the same item, using a user-supplied
///     <typeparamref name="TProcessor" /> (an <see cref="IProcessor{TSource, TResult}" />). Works on every
///     <see cref="DataSourceAttribute" /> dataset (Markdown, JSON, YAML, XML), for each item of a list and for a
///     single object. The processed value replaces whatever the file supplies for the member. Processing runs right
///     after binding, so references, groups and later datasets see the processed values. The processor type must be
///     declared under <c>Data/</c> or in a referenced package; it is created from the build-time service provider and disposed afterwards.
/// </summary>
/// <example>
///     <code>
/// public sealed record Post(string Slug, string RawMarkdown, [Process&lt;WordCounter&gt;(nameof(RawMarkdown))] int WordCount);
/// </code>
/// </example>
/// <typeparam name="TProcessor">A class implementing <c>IProcessor&lt;TSource, TResult&gt;</c> exactly once (checked at prebuild).</typeparam>
[AttributeUsage(
    AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Struct,
    AllowMultiple = true, Inherited = false)]
public sealed class ProcessAttribute<TProcessor> : ProcessAttributeBase where TProcessor : class
{
    /// <summary>Computes the member with <typeparamref name="TProcessor" /> from the member named <paramref name="source" />.</summary>
    /// <param name="source">Name of another member of the same item (not itself processed).</param>
    public ProcessAttribute(string source) : base(source)
    {
    }

    /// <summary>
    ///     Type-level form, placed on the item type: <typeparamref name="TProcessor" /> must be an
    ///     <see cref="IProcessor{TItem}" /> and may set several members at once.
    /// </summary>
    public ProcessAttribute() : base(null)
    {
    }

    internal override Type ProcessorType => typeof(TProcessor);
}

/// <summary>Computes a value from another one at build time. Use it with <see cref="ProcessAttribute{TProcessor}" />.</summary>
/// <typeparam name="TSource">The type of the source member (or a base type of it).</typeparam>
/// <typeparam name="TResult">The type produced; it must be assignable to the processed member's type.</typeparam>
public interface IProcessor<in TSource, TResult>
{
    /// <summary>Returns the value for the processed member.</summary>
    TResult Process(TSource source);
}

/// <summary>
///     Computes several members of an item at once. Use it with the type-level form of
///     <see cref="ProcessAttribute{TProcessor}" /> on the item type. Return the (new) item, for example with a
///     <c>with</c> expression, or <see cref="ProcessResult.Remove" /> to drop the item from the dataset. Returning
///     <c>null</c> (or a result wrapping <c>null</c>) is a build error.
/// </summary>
/// <typeparam name="TItem">The dataset's item type.</typeparam>
public interface IProcessor<TItem>
{
    /// <summary>Returns the item to keep (with its computed members set), or <see cref="ProcessResult.Remove" />.</summary>
    ProcessResult<TItem> Process(TItem item);
}

/// <summary>
///     What an <see cref="IProcessor{TItem}" /> returns: the item to keep, or a removal. Both
///     <c>return post with { ... };</c> and <c>return ProcessResult.Remove;</c> compile, as does
///     <c>=> post.Draft ? ProcessResult.Remove : post;</c>.
/// </summary>
/// <typeparam name="TItem">The dataset's item type.</typeparam>
public readonly struct ProcessResult<TItem> : IProcessResultBox
{
    private readonly TItem? _item;

    /// <summary>Keeps <paramref name="item" />.</summary>
    public ProcessResult(TItem item)
    {
        _item = item;
        IsRemoved = false;
    }

    private ProcessResult(bool removed)
    {
        _item = default;
        IsRemoved = removed;
    }

    /// <summary>True when the processor removed the item.</summary>
    public bool IsRemoved { get; }

    /// <summary>The kept item. Throws <see cref="InvalidOperationException" /> when <see cref="IsRemoved" />.</summary>
    public TItem Item => IsRemoved
        ? throw new InvalidOperationException("The item was removed; check IsRemoved before reading Item.")
        : _item!;

    object? IProcessResultBox.BoxedItem => _item;

    /// <summary>Keeps <paramref name="item" />.</summary>
    public static implicit operator ProcessResult<TItem>(TItem item) => new(item);

    /// <summary>Removes the item.</summary>
    public static implicit operator ProcessResult<TItem>(RemoveMarker _) => new(true);
}

/// <summary>Non-generic view of a <see cref="ProcessResult{TItem}" />, used by Bevel. Not for direct use.</summary>
internal interface IProcessResultBox
{
    bool IsRemoved { get; }
    object? BoxedItem { get; }
}

/// <summary>Type of <see cref="ProcessResult.Remove" />; converts to any <see cref="ProcessResult{TItem}" />.</summary>
public readonly struct RemoveMarker;

/// <summary>Helpers for <see cref="ProcessResult{TItem}" />.</summary>
public static class ProcessResult
{
    /// <summary>
    ///     Removes the item from its dataset. Later type-level processors do not run for it, and it is absent from
    ///     the data, groups and <c>[Unique]</c> checks. Not allowed in single-object datasets.
    /// </summary>
    public static RemoveMarker Remove => default;
}

/// <summary>
///     Calls a processor's <c>Process</c> method through a typed delegate bound once per processor, instead of
///     <see cref="MethodBase.Invoke(object, object[])" /> (boxing and argument array) for every item.
/// </summary>
internal static class ProcessorInvoker
{
    public static Func<object?, object?> Create(object instance, MethodInfo method)
    {
        try
        {
            var parameters = method.GetParameters();
            if (parameters.Length == 1 && !parameters[0].ParameterType.IsByRef && !method.ReturnType.IsByRef &&
                method.ReturnType != typeof(void))
                return (Func<object?, object?>)typeof(ProcessorInvoker)
                    .GetMethod(nameof(CreateCore), BindingFlags.NonPublic | BindingFlags.Static)!
                    .MakeGenericMethod(parameters[0].ParameterType, method.ReturnType)
                    .Invoke(null, [instance, method])!;
        }
        catch (Exception ex) when (ex is ArgumentException or TargetInvocationException or MissingMethodException
                                       or NotSupportedException or InvalidOperationException)
        {
            // fall through to reflection
        }

        return arg => method.Invoke(instance, [arg]);
    }

    private static Func<object?, object?> CreateCore<TIn, TOut>(object instance, MethodInfo method)
    {
        var call = (Func<TIn, TOut>)Delegate.CreateDelegate(typeof(Func<TIn, TOut>), instance, method);
        return arg => call((TIn)arg!);
    }
}

/// <summary>A type-level processor, planned by Bevel.Prebuild and run by the dataset loader.</summary>
internal sealed record TypeProcessorBinding(Type ProcessorType, object Instance, MethodInfo Method)
{
    private static readonly ConcurrentDictionary<Type, PropertyInfo?> KeyProperties = new();
    private Func<object?, object?>? _invoke;

    private Func<object?, object?> Invoke => _invoke ??= ProcessorInvoker.Create(Instance, Method);

    // The item's key (Slug, else Id) is only needed in messages.
    private static string Where(object item, string dataset, string where, TypeProcessorBinding b)
    {
        var prop = KeyProperties.GetOrAdd(item.GetType(), static t => t.GetProperty("Slug") ?? t.GetProperty("Id"));
        var key = prop?.GetValue(item)?.ToString();
        return
            $"Dataset '{dataset}': {where}{(string.IsNullOrEmpty(key) ? "" : $" (item '{key}')")}: processor '{b.ProcessorType.Name}'";
    }

    /// <summary>Runs the processors in order. Returns null (and the remover's name) when an item was removed.</summary>
    public static object? Apply(IReadOnlyList<TypeProcessorBinding> bindings, object item, string dataset,
        string where, out string? removedBy)
    {
        removedBy = null;
        foreach (var b in bindings)
        {
            object? result;
            try
            {
                result = b.Invoke(item);
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
                throw new GroupException("BEVEL085", $"{Where(item, dataset, where, b)} failed: {inner.Message}");
            }

            var box = (IProcessResultBox)result!;
            if (box.IsRemoved)
            {
                removedBy = b.ProcessorType.Name;
                return null;
            }

            item = box.BoxedItem ?? throw new GroupException("BEVEL085",
                $"{Where(item, dataset, where, b)} failed: it returned null. Return the item.");
        }

        return item;
    }
}

/// <summary>A processed member, planned by Bevel.Prebuild and run by the dataset loader.</summary>
internal sealed record ProcessorBinding(
    string Member,
    string Source,
    Type SourceType,
    Type ResultType,
    Type ProcessorType,
    object Instance,
    MethodInfo Method)
{
    private Func<object?, object?>? _invoke;

    private Func<object?, object?> Invoke => _invoke ??= ProcessorInvoker.Create(Instance, Method);

    public static void Apply(IReadOnlyList<ProcessorBinding> bindings, JsonObject obj, string dataset, string where)
    {
        foreach (var b in bindings)
        {
            var node = BevelBinding.Find(obj, b.Source);
            object? input = node is null
                ? b.SourceType.IsValueType ? Activator.CreateInstance(b.SourceType) : null
                : node.Deserialize(b.SourceType, BevelBinding.Options);
            object? result;
            try
            {
                result = b.Invoke(input);
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
                var key = (BevelBinding.Find(obj, "slug") ?? BevelBinding.Find(obj, "id"))?.ToString();
                throw new GroupException("BEVEL085",
                    $"Dataset '{dataset}': {where}{(string.IsNullOrEmpty(key) ? "" : $" (item '{key}')")}: processor '{b.ProcessorType.Name}' for member '{b.Member}' failed: {inner.Message}");
            }

            BevelBinding.Set(obj, b.Member, JsonSerializer.SerializeToNode(result, b.ResultType, BevelBinding.Options));
        }
    }
}

/// <summary>Base of <see cref="PostProcessAttribute{TProcessor}" />. Not used directly.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
public abstract class PostProcessAttributeBase : Attribute
{
    private protected PostProcessAttributeBase()
    {
    }

    /// <summary>Lower values run first. Equal values run in the order the attributes appear in the source file.</summary>
    public int Order { get; set; }

    internal abstract Type ProcessorType { get; }
}

/// <summary>
///     Runs <typeparamref name="TProcessor" /> (an <see cref="IDatasetProcessor{TItem}" />) once, after every item of
///     the dataset has been loaded, bound and processed (<see cref="ProcessAttribute{TProcessor}" />), and before
///     <c>OrderBy</c>, <c>[Unique]</c> and groups. Use it for work that needs the whole dataset: resolving
///     cross-references, previous/next links, navigation and link validation. Datasets listed in
///     <see cref="DependsOnAttribute" /> are loaded first, and the processor can read them through
///     <see cref="BevelLoadContext.Get{T}" /> (take the <see cref="BevelLoadContext" /> as a constructor
///     parameter). Only list datasets; the processor type must be declared under <c>Data/</c> or in a referenced package and is created from
///     the build-time service provider.
/// </summary>
/// <typeparam name="TProcessor">A class implementing <c>IDatasetProcessor&lt;TItem&gt;</c> exactly once (checked at prebuild).</typeparam>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true, Inherited = false)]
public sealed class PostProcessAttribute<TProcessor> : PostProcessAttributeBase where TProcessor : class
{
    internal override Type ProcessorType => typeof(TProcessor);
}

/// <summary>
///     Processes a whole dataset at build time. Use it with <see cref="PostProcessAttribute{TProcessor}" /> on the item type.
///     Report problems with <see cref="BevelLoadContext.ReportWarning" /> and <see cref="BevelLoadContext.ReportError" />.
/// </summary>
/// <typeparam name="TItem">The dataset's item type.</typeparam>
public interface IDatasetProcessor<TItem>
{
    /// <summary>
    ///     Returns the items of the dataset: the same list, a reordered or filtered one, or one with replaced items
    ///     (for example <c>items.Select(i =&gt; i with { ... })</c>). Returning <c>null</c> or a list containing <c>null</c>
    ///     is a build error.
    /// </summary>
    IReadOnlyList<TItem> Process(IReadOnlyList<TItem> items);
}

/// <summary>A dataset post-processor, planned by Bevel.Prebuild and run by the dataset loader.</summary>
internal sealed record PostProcessorBinding(Type ProcessorType, Type ItemType, object Instance, MethodInfo Method)
{
    /// <summary>Runs the processors in order over the dataset's item list (a <c>List&lt;TItem&gt;</c>).</summary>
    public static object Apply(IReadOnlyList<PostProcessorBinding> bindings, object list, string dataset)
    {
        foreach (var b in bindings)
        {
            object? result;
            try
            {
                result = b.Method.Invoke(b.Instance, [list]);
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
                throw new GroupException("BEVEL097",
                    $"Dataset '{dataset}': post-processor '{b.ProcessorType.Name}' failed: {inner.Message}");
            }

            if (result is not System.Collections.IEnumerable typed)
                throw new GroupException("BEVEL097",
                    $"Dataset '{dataset}': post-processor '{b.ProcessorType.Name}' returned null. Return the items.");
            var copy = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(b.ItemType))!;
            foreach (var item in typed)
                copy.Add(item ?? throw new GroupException("BEVEL097",
                    $"Dataset '{dataset}': post-processor '{b.ProcessorType.Name}' returned a list that contains null. Remove the item instead."));
            list = copy;
        }

        return list;
    }
}
