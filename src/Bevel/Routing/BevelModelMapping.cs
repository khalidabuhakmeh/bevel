using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Http;

namespace Bevel;

/// <summary>
///     Map-time validation for <c>MapStatic&lt;TPage&gt;(pattern, items)</c>: item type discovery, page contract,
///     route tokens.
/// </summary>
internal static class BevelModelMapping
{
    /// <summary>
    ///     Determines the item type <c>T</c> from the declared return type of an items delegate. Supports
    ///     <c>IEnumerable&lt;T&gt;</c> (incl. arrays/lists), <c>IAsyncEnumerable&lt;T&gt;</c>, and <c>Task&lt;…&gt;</c>/
    ///     <c>ValueTask&lt;…&gt;</c> of either.
    /// </summary>
    public static Type DiscoverItemType(Delegate items, string what)
    {
        var returnType = items.GetType().GetMethod("Invoke")!.ReturnType;
        var inner = returnType;

        if (returnType == typeof(void) || returnType == typeof(Task) || returnType == typeof(ValueTask))
            throw new InvalidOperationException(
                $"{what}: the items delegate returns {Name(returnType)}, not a collection. Return IEnumerable<T>, IAsyncEnumerable<T>, or Task<IEnumerable<T>> of your items.");

        if (returnType.IsGenericType &&
            (returnType.GetGenericTypeDefinition() == typeof(Task<>) ||
             returnType.GetGenericTypeDefinition() == typeof(ValueTask<>)))
            inner = returnType.GetGenericArguments()[0];

        if (inner == typeof(string))
            throw new InvalidOperationException(
                $"{what}: the items delegate returns string, which is not a collection of items. " +
                "Return IEnumerable<T> (e.g. (ISiteData d) => d.Posts), or use MapStatic(pattern, handler) for custom output.");

        if (typeof(IResult).IsAssignableFrom(inner))
            throw new InvalidOperationException(
                $"{what}: the items delegate returns {Name(inner)} (an IResult). The items delegate must return the items themselves (IEnumerable<T>), not a response. " +
                "Use MapStatic(pattern, handler) for handlers that return results.");

        var found = new List<Type>();
        foreach (var candidate in inner.IsInterface ? inner.GetInterfaces().Append(inner) : inner.GetInterfaces())
            if (candidate.IsGenericType &&
                (candidate.GetGenericTypeDefinition() == typeof(IEnumerable<>) ||
                 candidate.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>)))
                found.Add(candidate.GetGenericArguments()[0]);

        var distinct = found.Distinct().ToList();
        if (distinct.Count == 1) return distinct[0];

        if (distinct.Count > 1)
            throw new InvalidOperationException(
                $"{what}: the items delegate returns {Name(inner)}, which is a collection of several item types ({string.Join(", ", distinct.Select(Name))}). " +
                "Declare the return type as IEnumerable<T> for the one you want.");

        if (typeof(IEnumerable).IsAssignableFrom(inner))
            throw new InvalidOperationException(
                $"{what}: the items delegate returns non-generic {Name(inner)}, so Bevel cannot know the item type. Return IEnumerable<T> (e.g. IReadOnlyList<BlogPost>).");

        throw new InvalidOperationException(
            $"{what}: the items delegate returns {Name(inner)}, which is not a collection. " +
            "Return IEnumerable<T>, IAsyncEnumerable<T>, or Task<…>/ValueTask<…> of one.");
    }

    /// <summary>
    ///     Validates that <paramref name="pageType" /> has exactly one parameter able to receive
    ///     <paramref name="modelType" />, and that route tokens exist on it.
    /// </summary>
    public static void ValidateContract(string what, Type pageType, Type modelType, BevelRouteTemplate template)
    {
        var parameters = pageType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.CanWrite && p.GetCustomAttribute<ParameterAttribute>() is not null)
            .ToList();
        var marked = parameters.Where(static p => p.GetCustomAttribute<ModelAttribute>() is not null).ToList();
        if (marked.Count > 1)
            throw new InvalidOperationException(
                $"{what}: {pageType.Name} marks {marked.Count} parameters with [Model] ({string.Join(", ", marked.Select(m => m.Name))}); mark exactly one.");

        if (marked.Count == 1)
        {
            if (!marked[0].PropertyType.IsAssignableFrom(modelType))
                throw new InvalidOperationException(
                    $"{what}: the items are {Name(modelType)}, but [Model] parameter {pageType.Name}.{marked[0].Name} is {Name(marked[0].PropertyType)}, which cannot receive them. " +
                    $"Change the parameter type or return {Name(marked[0].PropertyType)} items.");
        }
        else
        {
            var candidates = parameters.Where(p => p.PropertyType.IsAssignableFrom(modelType)).ToList();
            if (candidates.Count == 0)
            {
                var existing = parameters.Count == 0
                    ? "it has no [Parameter] properties"
                    : $"its parameters are {string.Join(", ", parameters.Select(p => $"{p.Name} ({Name(p.PropertyType)})"))}";
                throw new InvalidOperationException(
                    $"{what}: the items are {Name(modelType)}, but {pageType.Name} has no [Parameter] that can receive a {Name(modelType)} ({existing}). Add one:\n" +
                    $"    [Parameter] public {Name(modelType)} Model {{ get; set; }} = default!;");
            }

            if (candidates.Count > 1)
                throw new InvalidOperationException(
                    $"{what}: {pageType.Name} has {candidates.Count} [Parameter]s assignable from {Name(modelType)} ({string.Join(", ", candidates.Select(c => c.Name))}). " +
                    "Mark the one that receives the item with [Model].");
        }

        ValidateTokens(what, modelType, template);
    }

    /// <summary>Validates that every route token resolves on <paramref name="modelType" />.</summary>
    public static void ValidateTokens(string what, Type modelType, BevelRouteTemplate template)
    {
        foreach (var token in template.TokenPaths)
            if (!TokenResolves(modelType, token, template.TokenPaths.Count == 1))
            {
                var available = modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(static p => p.GetIndexParameters().Length == 0)
                    .Select(static p => p.Name);
                throw new InvalidOperationException(
                    $"{what}: route token '{{{token}}}' does not match any property of {Name(modelType)}. Available properties: {string.Join(", ", available)}.");
            }
    }

    public static string Name(Type type)
    {
        if (!type.IsGenericType) return type.Name;
        var tick = type.Name.IndexOf('`');
        var baseName = tick >= 0 ? type.Name[..tick] : type.Name;
        return $"{baseName}<{string.Join(", ", type.GetGenericArguments().Select(Name))}>";
    }

    public static string Describe(Type page, string pattern, bool items)
    {
        return items ? $"MapStatic<{page.Name}>(\"{pattern}\", items)" : $"MapStatic<{page.Name}>(\"{pattern}\")";
    }

    private static bool TokenResolves(Type modelType, string path, bool onlyToken)
    {
        var underlying = Nullable.GetUnderlyingType(modelType) ?? modelType;
        if (onlyToken && (underlying.IsPrimitive || underlying.IsEnum || underlying == typeof(string) ||
                          underlying == typeof(decimal)
                          || underlying == typeof(Guid) || underlying == typeof(DateOnly) ||
                          underlying == typeof(TimeOnly)
                          || underlying == typeof(DateTime) || underlying == typeof(DateTimeOffset)))
            return true;

        var current = modelType;
        foreach (var segment in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var prop = current.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .FirstOrDefault(p =>
                    p.GetIndexParameters().Length == 0 &&
                    string.Equals(p.Name, segment, StringComparison.OrdinalIgnoreCase));
            var field = prop is null
                ? current.GetField(segment, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)
                : null;
            if (prop is null && field is null)
                // Dictionaries / loosely typed values cannot be checked statically.
                return typeof(IDictionary).IsAssignableFrom(current)
                       || current.GetInterfaces().Any(static i =>
                           i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDictionary<,>))
                       || current == typeof(object);
            current = prop?.PropertyType ?? field!.FieldType;
        }

        return true;
    }
}

/// <summary>
///     Invokes user delegates with Minimal-API-style parameter resolution (services, <see cref="CancellationToken" />
///     , <see cref="IServiceProvider" />).
/// </summary>
internal static class BevelDelegateInvoker
{
    public static async Task<object?> InvokeAsync(Delegate handler, IServiceProvider services,
        CancellationToken cancellationToken, HttpContext? http = null)
    {
        var parameters = handler.GetType().GetMethod("Invoke")!.GetParameters();
        var args = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++)
        {
            var p = parameters[i];
            if (p.ParameterType == typeof(CancellationToken))
            {
                args[i] = cancellationToken;
            }
            else if (p.ParameterType == typeof(IServiceProvider))
            {
                args[i] = services;
            }
            else if (p.ParameterType == typeof(HttpContext) || p.ParameterType == typeof(HttpRequest) ||
                     p.ParameterType == typeof(HttpResponse))
            {
                // The export renders each route with its own HttpContext (GET, the route's path, the response body is the output file).
                if (http is null)
                    throw new InvalidOperationException(
                        $"Parameter '{p.Name}' of type '{p.ParameterType.Name}' is only available to MapStatic(route, handler) handlers, not here.");
                args[i] = p.ParameterType == typeof(HttpContext) ? http
                    : p.ParameterType == typeof(HttpRequest) ? http.Request
                    : http.Response;
            }
            else
            {
                var resolved = services.GetService(p.ParameterType);
                if (resolved is null && !p.HasDefaultValue)
                    throw new InvalidOperationException(
                        $"Unable to resolve parameter '{p.Name}' of type '{p.ParameterType.FullName}' for Bevel static endpoint handler.");
                args[i] = resolved ?? p.DefaultValue;
            }
        }

        object? raw;
        try
        {
            raw = handler.DynamicInvoke(args);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }

        var declared = handler.Method.ReturnType;
        var voidLike = declared == typeof(Task) || declared == typeof(ValueTask);
        if (raw is ValueTask plain) raw = plain.AsTask(); // void-like: awaited below, empty result
        else if (raw is not null && raw.GetType() is { IsGenericType: true } t &&
                 t.GetGenericTypeDefinition() == typeof(ValueTask<>)) raw = t.GetMethod("AsTask")!.Invoke(raw, null);

        if (raw is Task task)
        {
            await task.ConfigureAwait(false);
            // Declared Task / ValueTask is void-like even when the runtime task carries a result (e.g. WriteAsync's Task<FlushResult>).
            if (voidLike)
                return null;
            // Async state-machine boxes are Task<T> subclasses: find the real Task<T> base, never trust the runtime type's own args.
            Type? resultTask = null;
            for (var tt = task.GetType(); tt is not null; tt = tt.BaseType)
                if (tt.IsGenericType && tt.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    resultTask = tt;
                    break;
                }

            raw = resultTask is not null &&
                  resultTask.GetGenericArguments()[0].FullName != "System.Threading.Tasks.VoidTaskResult"
                ? resultTask.GetProperty("Result")?.GetValue(task)
                : null;
        }

        return raw;
    }

    /// <summary>Runs an items delegate and materializes the sequence (sync or async) into a list.</summary>
    public static Task<IReadOnlyList<object?>> LoadItemsAsync(Delegate items, IServiceProvider services,
        CancellationToken cancellationToken)
    {
        return LoadItemsAsync(items, services, null, cancellationToken);
    }

    /// <summary>
    ///     Like <see cref="LoadItemsAsync(Delegate, IServiceProvider, CancellationToken)" />, but with a bound: when
    ///     <paramref name="maxItems" /> is set, enumeration stops as soon as that many items were produced and
    ///     cancellation is honoured between items. With <c>null</c> every item is read (the default for export, sitemaps
    ///     and live routing).
    /// </summary>
    public static async Task<IReadOnlyList<object?>> LoadItemsAsync(Delegate items, IServiceProvider services,
        int? maxItems, CancellationToken cancellationToken)
    {
        var raw = await InvokeAsync(items, services, cancellationToken).ConfigureAwait(false);
        switch (raw)
        {
            case null:
                return [];
            case IEnumerable sync when maxItems is null:
                return sync.Cast<object?>().ToList();
            case IEnumerable sync:
            {
                var list = new List<object?>();
                if (maxItems <= 0) return list;
                foreach (var item in sync)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    list.Add(item);
                    if (list.Count >= maxItems) break;
                }

                return list;
            }
        }

        var asyncType = raw.GetType().GetInterfaces()
            .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>));
        if (asyncType is null)
            throw new InvalidOperationException(
                $"The items delegate returned {raw.GetType().Name}, which is not a collection.");

        var drain = typeof(BevelDelegateInvoker).GetMethod(nameof(DrainAsync),
                BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(asyncType.GetGenericArguments()[0]);
        return await ((Task<IReadOnlyList<object?>>)drain.Invoke(null, [raw, maxItems, cancellationToken])!)
            .ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<object?>> DrainAsync<T>(IAsyncEnumerable<T> source, int? maxItems,
        CancellationToken cancellationToken)
    {
        var list = new List<object?>();
        if (maxItems <= 0) return list;
        await foreach (var item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            list.Add(item);
            if (list.Count >= maxItems) break;
        }

        return list;
    }

    /// <summary>Converts a handler's raw return value into an <see cref="IResult" />.</summary>
    public static IResult ToResult(object? raw)
    {
        return raw switch
        {
            IResult result => result,
            string text => BevelResults.Html(text),
            null => Results.Empty,
            _ => BevelResults.Json(raw)
        };
    }
}
