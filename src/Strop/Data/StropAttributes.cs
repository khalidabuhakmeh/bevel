namespace Strop;

/// <summary>
///     Marks a static Razor component as opting out of <see cref="StropOptions.DefaultLayout" />.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StropNoLayoutAttribute : Attribute;

/// <summary>
///     Provides metadata for a prebuild <see cref="IStropDataLoader" />, including optional route constant generation.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StropDataSetAttribute : Attribute
{
    /// <summary>Marks a class as a data set, optionally with an explicit dataset name.</summary>
    public StropDataSetAttribute(string? name = null)
    {
        Name = name;
    }

    /// <summary>
    ///     Overrides the property name on the generated data interface/class.
    /// </summary>
    public string? Name { get; }

    /// <summary>Removed: routes live in <c>MapStatic(...)</c>, not on data.</summary>
    [Obsolete(
        "Routes are declared only at the mapping site: app.MapStatic<TPage>(\"/pattern/{Token}\").From(...) in Program.cs. Remove this property; use ISiteLinks to build links.",
        true)]
    public string? RoutePattern { get; set; }

    /// <summary>Removed: routes live in <c>MapStatic(...)</c>, not on data.</summary>
    [Obsolete(
        "Routes are declared only at the mapping site: app.MapStatic<TPage>(\"/pattern/{Token}\").From(...) in Program.cs. Remove this property; use ISiteLinks to build links.",
        true)]
    public string? RouteKeyProperty { get; set; }
}

/// <summary>
///     Declares that a prebuild data loader depends on one or more named datasets running first.
/// </summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
public sealed class StropDependsOnAttribute : Attribute
{
    /// <summary>Declares the datasets that must be loaded before this one.</summary>
    public StropDependsOnAttribute(params string[] datasetNames)
    {
        DatasetNames = datasetNames ?? [];
    }

    /// <summary>Names of the datasets this dataset depends on.</summary>
    public string[] DatasetNames { get; }
}

/// <summary>
///     Controls execution ordering among prebuild data loaders. Lower values run first.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class StropOrderAttribute : Attribute
{
    /// <summary>Sets the load order of a dataset relative to others.</summary>
    public StropOrderAttribute(int order)
    {
        Order = order;
    }

    /// <summary>The load order value; lower values load first.</summary>
    public int Order { get; }
}

/// <summary>
///     Emitted on the compiled assembly by Strop prebuild codegen so <c>AddStrop()</c> can automatically register
///     the generated data interface and frozen implementation in DI.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class StropDataRegistrationAttribute : Attribute
{
    /// <summary>Registers a generated data implementation for its interface.</summary>
    public StropDataRegistrationAttribute(Type interfaceType, Type implementationType)
    {
        InterfaceType = interfaceType;
        ImplementationType = implementationType;
    }

    /// <summary>The service interface type.</summary>
    public Type InterfaceType { get; }

    /// <summary>The implementation type registered for <see cref="InterfaceType" />.</summary>
    public Type ImplementationType { get; }
}

/// <summary>
///     Marks the <c>[Parameter]</c> of a page component that receives the model item when the component has
///     more than one parameter assignable from the item type (<c>MapStatic&lt;TPage&gt;(pattern, items)</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class StropModelAttribute : Attribute;

/// <summary>
///     Declares a file-backed prebuild dataset directly on a record/class, without writing an
///     <see cref="IStropDataLoader" />.
///     The format is chosen by file extension (.json, .yaml/.yml, .xml, .md/.markdown) or a directory (Markdown
///     documents).
///     A root array/sequence yields <c>IReadOnlyList&lt;T&gt;</c>; a root object/mapping yields <c>T</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = true)]
public sealed class StropDataSourceAttribute : Attribute
{
    private int? _order;

    /// <summary>Declares a dataset loaded from a file or directory at build time.</summary>
    public StropDataSourceAttribute(string name, string path)
    {
        Name = name;
        Path = path;
    }

    /// <summary>Dataset property name on the generated site data.</summary>
    public string Name { get; }

    /// <summary>File or directory path, relative to the project root.</summary>
    public string Path { get; }

    /// <summary>For XML sources: element name of each list item. When omitted the root element binds to a single <c>T</c>.</summary>
    public string? Element { get; set; }

    /// <summary>Removed: routes live in <c>MapStatic(...)</c>, not on data.</summary>
    [Obsolete(
        "Routes are declared only at the mapping site: app.MapStatic<TPage>(\"/pattern/{Token}\").From(...) in Program.cs. Remove this property; use ISiteLinks to build links.",
        true)]
    public string? RoutePattern { get; set; }

    /// <summary>Removed: routes live in <c>MapStatic(...)</c>, not on data.</summary>
    [Obsolete(
        "Routes are declared only at the mapping site: app.MapStatic<TPage>(\"/pattern/{Token}\").From(...) in Program.cs. Remove this property; use ISiteLinks to build links.",
        true)]
    public string? RouteKeyProperty { get; set; }

    /// <summary>Tie-breaker among datasets that are ready to run. Lower values run first.</summary>
    public int Order
    {
        get => _order ?? 0;
        set => _order = value;
    }

    /// <summary>True when <see cref="Order" /> was set explicitly.</summary>
    public bool HasOrder => _order.HasValue;

    /// <summary>
    ///     Comma-separated member names, each optionally followed by <c>asc</c>/<c>desc</c> (e.g. <c>"Date desc, Title"</c>).
    ///     Applies to list datasets after loading.
    /// </summary>
    public string? OrderBy { get; set; }

    /// <summary>Markdown datasets skip documents with <c>draft: true</c> unless this is set. Default false.</summary>
    public bool IncludeDrafts { get; set; }
}

/// <summary>
///     Resolves a member from another dataset by key. The referenced dataset is automatically a dependency.
///     Works on Markdown, JSON and YAML <see cref="StropDataSourceAttribute" /> datasets.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, Inherited = false)]
public sealed class StropReferenceAttribute : Attribute
{
    /// <summary>Marks a member as a reference to an item in another dataset, stored as that item's key.</summary>
    public StropReferenceAttribute(string dataset)
    {
        Dataset = dataset;
    }

    /// <summary>Name of the referenced dataset (a list).</summary>
    public string Dataset { get; }

    /// <summary>Source key name holding the id(s). Default: <c>{member}Id</c>, then <c>{member}</c>.</summary>
    public string? From { get; set; }

    /// <summary>Key member on the referenced item. Default <c>Id</c>.</summary>
    public string Key { get; set; } = "Id";

    /// <summary>When true (default) a missing key or unknown id is a build error.</summary>
    public bool Required { get; set; } = true;
}
