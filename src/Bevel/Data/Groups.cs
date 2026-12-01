using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;

namespace Bevel;

/// <summary>
///     Base of the attributes that turn a property of a dataset item into its own dataset of groups (tags, categories,
///     months, flags...). Put exactly one of them on a constructor parameter or property of the item type of a
///     <see cref="DataSourceAttribute" /> dataset (or of a loader whose element type is known):
///     <list type="bullet">
///         <item>
///             <description><see cref="GroupByAttribute" />: text (<c>string</c>, <c>string[]</c>, ...).</description>
///         </item>
///         <item>
///             <description><see cref="GroupByDateAttribute" />: dates, per year, month or day.</description>
///         </item>
///         <item>
///             <description><see cref="GroupByFlagAttribute" />: <c>bool</c>.</description>
///         </item>
///         <item>
///             <description>
///                 <see cref="GroupByAttribute{TGrouper}" />: anything else, through a custom
///                 <see cref="IGrouper{TValue, TGroupValue}" />.
///             </description>
///         </item>
///     </list>
///     Prebuild adds the group as a property of the parent dataset's collection (<c>data.Posts.Tags</c>) and generates a
///     <c>public sealed partial record</c> deriving from <see cref="Group{TItem, TValue}" />, nested in a static
///     <c>&lt;ItemType&gt;Groups</c> class in the generated namespace.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, Inherited = false)]
public abstract class GroupByAttributeBase : Attribute
{
    /// <summary>The default <see cref="OrderBy" /> for text members.</summary>
    public const string DefaultOrderBy = "Count desc, Text";

    /// <summary>The default <see cref="OrderBy" /> for date and flag members.</summary>
    public const string DefaultValueOrderBy = "Value desc";

    /// <summary>Creates a grouping attribute.</summary>
    /// <param name="name">
    ///     Name of the group: the property on the parent dataset's collection, e.g. <c>Tags</c> for
    ///     <c>data.Posts.Tags</c>.
    /// </param>
    private protected GroupByAttributeBase(string name)
    {
        Name = name;
    }

    /// <summary>Name of the group (a property on the parent dataset's collection).</summary>
    public string Name { get; }

    /// <summary>
    ///     Name of the generated group type, nested in the generated <c>&lt;ItemType&gt;Groups</c> class. Default: the
    ///     singular
    ///     of <see cref="Name" /> (<c>Tags</c> becomes <c>BlogPostGroups.Tag</c>, <c>Categories</c> becomes
    ///     <c>BlogPostGroups.Category</c>).
    /// </summary>
    public string? TypeName { get; set; }

    /// <summary>
    ///     Member of the item type that identifies it (unique within the parent dataset). Default <c>Slug</c>, then
    ///     <c>Id</c>.
    /// </summary>
    public string? Key { get; set; }

    /// <summary>Name of the parent dataset. Needed only when the item type is the item type of several datasets.</summary>
    public string? Source { get; set; }

    /// <summary>
    ///     Order of the groups: comma-separated <c>Text</c>, <c>Slug</c>, <c>Value</c> or <c>Count</c>, each optionally
    ///     followed by
    ///     <c>asc</c>/<c>desc</c>. Default: <c>"Count desc, Text"</c> for text, <c>"Value desc"</c> for dates (newest first)
    ///     and
    ///     flags (true first); for a custom grouper <c>"Value"</c> when its value type is comparable, otherwise
    ///     <c>"Count desc, Text"</c>.
    /// </summary>
    public string? OrderBy { get; set; }

    /// <summary>The grouper type for <see cref="GroupByAttribute{TGrouper}" />; null for the built-in attributes.</summary>
    internal virtual Type? GrouperType => null;

    /// <summary>Returns the default generated type name for a group name (<c>Tags</c> → <c>Tag</c>).</summary>
    public static string DefaultTypeName(string name)
    {
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
            if (char.IsLetterOrDigit(ch) || ch == '_')
                sb.Append(sb.Length == 0 ? char.ToUpperInvariant(ch) : ch);

        return Singularize(sb.ToString());
    }

    private static string Singularize(string word)
    {
        static bool Ends(string w, string suffix)
        {
            return w.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
        }

        if (word.Length < 4) return word;
        if (Ends(word, "ies")) return word[..^3] + (char.IsUpper(word[^3]) ? "Y" : "y");
        if (Ends(word, "sses")) return word[..^2];
        if (Ends(word, "xes") || Ends(word, "ches") || Ends(word, "shes") || Ends(word, "zes")) return word[..^2];
        if (Ends(word, "ses") || Ends(word, "ves")) return word; // unsure: keep as is
        if (Ends(word, "ss") || Ends(word, "us") || Ends(word, "is")) return word;
        if (Ends(word, "s")) return word[..^1];
        return word;
    }
}

/// <summary>
///     Groups items by a text member: <c>string</c>, <c>string?</c>, <c>string[]</c>, <c>IReadOnlyList&lt;string&gt;</c>,
///     <c>IEnumerable&lt;string&gt;</c> or <c>List&lt;string&gt;</c>. Values are trimmed, empty values are skipped and
///     values
///     are grouped case-insensitively by slug; <c>Text</c> is the first spelling found. The generated type derives from
///     <c>Group&lt;TItem, string&gt;</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, Inherited = false)]
public sealed class GroupByAttribute : GroupByAttributeBase
{
    /// <summary>Declares a group of text values.</summary>
    /// <param name="name">Name of the group (a property on the parent dataset's collection).</param>
    public GroupByAttribute(string name) : base(name)
    {
    }
}

/// <summary>
///     Groups items by a date member (<c>DateOnly</c>, <c>DateTime</c>, <c>DateTimeOffset</c> and nullable forms; null is
///     skipped) into one group per <see cref="Period" />. <c>Value</c> is the <c>DateOnly</c> at the start of the period;
///     the date
///     component is used as written (a <c>DateTimeOffset</c> contributes its own <c>.Date</c>; no time-zone conversion).
///     <c>Slug</c> is <c>2026</c>, <c>2026-11</c> or <c>2026-11-25</c>; <c>Text</c> is <c>2026</c>, <c>November 2026</c>
///     or
///     <c>November 25, 2026</c> (invariant culture) unless <see cref="Format" /> is set. The generated type derives from
///     <c>Group&lt;TItem, DateOnly&gt;</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, Inherited = false)]
public sealed class GroupByDateAttribute : GroupByAttributeBase
{
    /// <summary>Declares one group per year, month or day.</summary>
    /// <param name="name">Name of the group (a property on the parent dataset's collection).</param>
    /// <param name="period">Size of each group.</param>
    public GroupByDateAttribute(string name, GroupPeriod period) : base(name)
    {
        Period = period;
    }

    /// <summary>Size of each group.</summary>
    public GroupPeriod Period { get; }

    /// <summary>
    ///     .NET date format string (invariant culture) applied to <c>Value</c> to produce <c>Text</c>. Does not change
    ///     <c>Slug</c>.
    /// </summary>
    public string? Format { get; set; }
}

/// <summary>
///     Groups items by a <c>bool</c> or <c>bool?</c> member into a <c>true</c> and a <c>false</c> group (null is skipped).
///     <c>Slug</c> is the slug of the text (<c>yes</c>/<c>no</c> by default). The generated type derives from
///     <c>Group&lt;TItem, bool&gt;</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, Inherited = false)]
public sealed class GroupByFlagAttribute : GroupByAttributeBase
{
    /// <summary>Declares the true and false groups.</summary>
    /// <param name="name">Name of the group (a property on the parent dataset's collection).</param>
    /// <param name="trueText">Text of the <c>true</c> group.</param>
    /// <param name="falseText">Text of the <c>false</c> group.</param>
    public GroupByFlagAttribute(string name, string trueText = "Yes", string falseText = "No") : base(name)
    {
        TrueText = trueText;
        FalseText = falseText;
    }

    /// <summary>Text of the <c>true</c> group.</summary>
    public string TrueText { get; }

    /// <summary>Text of the <c>false</c> group.</summary>
    public string FalseText { get; }
}

/// <summary>
///     Groups items by a custom <typeparamref name="TGrouper" />, an <see cref="IGrouper{TValue, TGroupValue}" /> that
///     categorizes the value of the member (or each element, for collection members). The grouper is created once per
///     attribute from the build-time service container (<see cref="IBevelDataStartup" />), so it can take dependencies.
///     It must be declared under <c>Data/</c> or in a referenced package (prebuild compiles only that folder plus package references).
/// </summary>
/// <typeparam name="TGrouper">A class implementing <c>IGrouper&lt;TValue, TGroupValue&gt;</c> (checked at prebuild).</typeparam>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property, Inherited = false)]
public sealed class GroupByAttribute<TGrouper> : GroupByAttributeBase where TGrouper : class
{
    /// <summary>Declares a group built by <typeparamref name="TGrouper" />.</summary>
    /// <param name="name">Name of the group (a property on the parent dataset's collection).</param>
    public GroupByAttribute(string name) : base(name)
    {
    }

    internal override Type? GrouperType => typeof(TGrouper);
}

/// <summary>
///     Categorizes a value into zero or more groups. Implement it for any type and use it with
///     <see cref="GroupByAttribute{TGrouper}" />. Return no keys to leave the value ungrouped. Groups with the same slug
///     are merged.
/// </summary>
/// <typeparam name="TValue">
///     The type of the value to categorize (the member type, or the element type of a collection
///     member).
/// </typeparam>
/// <typeparam name="TGroupValue">The type of <c>Value</c> on the generated group type (for example an enum or a range).</typeparam>
public interface IGrouper<in TValue, TGroupValue>
{
    /// <summary>Returns the groups <paramref name="value" /> belongs to. Never called with null.</summary>
    IEnumerable<GroupKey<TGroupValue>> GetGroups(TValue value);
}

/// <summary>One group a value belongs to, returned by <see cref="IGrouper{TValue, TGroupValue}" />.</summary>
/// <typeparam name="TGroupValue">The type of the group value.</typeparam>
/// <param name="Value">The typed value of the group. For groups sharing a slug, the first one seen wins.</param>
/// <param name="Text">Display text (must not be empty).</param>
/// <param name="Slug">URL-safe identity of the group. When null, <c>BevelSlug.Slugify(Text)</c>.</param>
public readonly record struct GroupKey<TGroupValue>(TGroupValue Value, string Text, string? Slug = null);

/// <summary>The size of each group for date members of <see cref="GroupByAttributeBase" />.</summary>
public enum GroupPeriod
{
    /// <summary>One group per year (slug <c>2026</c>).</summary>
    Year,

    /// <summary>One group per month (slug <c>2026-11</c>).</summary>
    Month,

    /// <summary>One group per day (slug <c>2026-11-25</c>).</summary>
    Day
}

/// <summary>
///     One group of a <see cref="GroupByAttributeBase" /> dataset: a distinct value (a tag, a category...) and the
///     items of the parent dataset that carry it. Prebuild generates a derived <c>partial record</c> per group dataset
///     (for example <c>TagGroup</c>) that is what the generated site data exposes.
/// </summary>
/// <typeparam name="TItem">Item type of the parent dataset.</typeparam>
public record Group<TItem>
{
    /// <summary>Display text: the first spelling of the value found in the parent dataset order.</summary>
    public string Text { get; init; } = "";

    /// <summary>
    ///     URL-safe slug of <see cref="Text" />; the group's identity (values differing only by case or punctuation share
    ///     it).
    /// </summary>
    public string Slug { get; init; } = "";

    /// <summary>Key values of the parent items in this group, in parent order. This is what the snapshot stores.</summary>
    public IReadOnlyList<string> Keys { get; init; } = [];

    /// <summary>
    ///     The parent items in this group, in parent order. After hydration these are the very instances held by the
    ///     parent dataset, so reference equality holds.
    /// </summary>
    public IReadOnlyList<TItem> Items { get; init; } = [];

    /// <summary>Number of items in this group.</summary>
    [JsonIgnore]
    public int Count => Items.Count;
}

/// <summary>
///     A <see cref="Group{TItem}" /> that also carries the typed value it groups by. Generated group types derive from
///     this: <c>string</c> for string members (Value = Text), <c>bool</c>, or <c>DateOnly</c> (start of the period).
/// </summary>
/// <typeparam name="TItem">Item type of the parent dataset.</typeparam>
/// <typeparam name="TValue">Type of the group value.</typeparam>
public record Group<TItem, TValue> : Group<TItem>
{
    /// <summary>The value of this group: the text, the boolean, or the first day of the period.</summary>
    public TValue Value { get; init; } = default!;
}

/// <summary>Snapshot form of a group: its keys and value. Used by generated code; not intended for direct use.</summary>
/// <param name="Text">Display text.</param>
/// <param name="Slug">Group slug.</param>
/// <param name="Keys">Parent item keys.</param>
/// <param name="Value">The group value; left out for string groups (the value is the text).</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed record GroupSnapshot<TValue>(string Text, string Slug, string[] Keys, TValue? Value = default);

/// <summary>Hydration support for generated group types. Used by generated code; not intended for direct use.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GroupSupport
{
    /// <summary>Rebuilds groups from their snapshot, linking each key to the parent dataset's own instance.</summary>
    public static IReadOnlyList<TGroup> Hydrate<TItem, TValue, TGroup>(
        IReadOnlyList<GroupSnapshot<TValue>> snapshot,
        IEnumerable<TItem> parent,
        Func<TItem, object?> key,
        Func<string, string, TValue, IReadOnlyList<string>, IReadOnlyList<TItem>, TGroup> create)
        where TItem : class
        where TGroup : Group<TItem, TValue>
    {
        var index = BevelReferences.BuildIndex(parent, key);
        var result = new List<TGroup>(snapshot.Count);
        foreach (var g in snapshot)
        {
            var items = new List<TItem>(g.Keys.Length);
            foreach (var k in g.Keys)
                items.Add(index.TryGetValue(k, out var item)
                    ? item
                    : throw new InvalidOperationException($"Group '{g.Text}': no parent item with key '{k}'."));
            var value = typeof(TValue) == typeof(string) && g.Value is null ? (TValue)(object)g.Text : g.Value!;
            result.Add(create(g.Text, g.Slug, value, g.Keys, items));
        }

        return result;
    }
}

/// <summary>What kind of value a <see cref="GroupByAttributeBase" /> member holds.</summary>
internal enum GroupKind
{
    Unsupported,
    String,
    Strings,
    Bool,
    Date,
    Custom
}

/// <summary>How a member's values reach a grouper.</summary>
/// <param name="Interface">The <c>IGrouper&lt;,&gt;</c> interface used.</param>
/// <param name="InputType">The grouper's <c>TValue</c>.</param>
/// <param name="ValueType">The grouper's <c>TGroupValue</c> (the group's value type).</param>
/// <param name="Many">True when the member is a collection applied per element.</param>
internal sealed record GrouperBinding(Type Interface, Type InputType, Type ValueType, bool Many);

internal sealed class StringGrouper : IGrouper<string, string>
{
    public IEnumerable<GroupKey<string>> GetGroups(string value)
    {
        var text = value.Trim();
        if (text.Length > 0) yield return new GroupKey<string>(text, text);
    }
}

internal sealed class BoolGrouper(string trueText, string falseText) : IGrouper<bool, bool>
{
    public IEnumerable<GroupKey<bool>> GetGroups(bool value)
    {
        yield return new GroupKey<bool>(value, value ? trueText : falseText);
    }
}

internal sealed class DateGrouper(GroupPeriod period, string? format) : IGrouper<DateOnly, DateOnly>
{
    public IEnumerable<GroupKey<DateOnly>> GetGroups(DateOnly day)
    {
        var start = period switch
        {
            GroupPeriod.Year => new DateOnly(day.Year, 1, 1),
            GroupPeriod.Month => new DateOnly(day.Year, day.Month, 1),
            _ => day
        };
        var inv = CultureInfo.InvariantCulture;
        var defaultFormat = period switch
        {
            GroupPeriod.Year => "yyyy", GroupPeriod.Month => "MMMM yyyy", _ => "MMMM d, yyyy"
        };
        var slugFormat =
            period switch { GroupPeriod.Year => "yyyy", GroupPeriod.Month => "yyyy-MM", _ => "yyyy-MM-dd" };
        yield return new GroupKey<DateOnly>(start, start.ToString(format ?? defaultFormat, inv),
            start.ToString(slugFormat, inv));
    }
}

/// <summary>A member of an item type annotated with <see cref="GroupByAttributeBase" />.</summary>
internal sealed record GroupMember(
    string Member,
    PropertyInfo? Property,
    Type MemberType,
    GroupByAttributeBase Attr,
    IReadOnlyList<GroupByAttributeBase>? All = null,
    string? Conflict = null)
{
    public bool IsCustom => Attr.GrouperType is not null;

    /// <summary>The kind of value the member's CLR type holds, whatever the attribute says.</summary>
    public GroupKind TypeKind => KindOf(MemberType);

    /// <summary>
    ///     The effective kind: the attribute's kind when the member type fits it, otherwise
    ///     <see cref="GroupKind.Unsupported" />.
    /// </summary>
    public GroupKind Kind => Attr switch
    {
        _ when IsCustom => GroupKind.Custom,
        GroupByDateAttribute => TypeKind == GroupKind.Date ? GroupKind.Date : GroupKind.Unsupported,
        GroupByFlagAttribute => TypeKind == GroupKind.Bool ? GroupKind.Bool : GroupKind.Unsupported,
        _ => TypeKind is GroupKind.String or GroupKind.Strings ? TypeKind : GroupKind.Unsupported
    };

    /// <summary>The attribute that fits the member's CLR type, for the "wrong attribute" hint.</summary>
    public string SuggestedAttribute => TypeKind switch
    {
        GroupKind.Date => "[GroupByDate(\"Name\", GroupPeriod.Month)]",
        GroupKind.Bool => "[GroupByFlag(\"Name\")]",
        GroupKind.String or GroupKind.Strings => "[GroupBy(\"Name\")]",
        _ => "[GroupBy<TGrouper>(\"Name\")] with an IGrouper<TValue, TGroupValue>"
    };

    /// <summary>The attribute used, for messages.</summary>
    public string AttributeName => Attr switch
    {
        GroupByDateAttribute => "GroupByDate",
        GroupByFlagAttribute => "GroupByFlag",
        _ when IsCustom => "GroupBy<TGrouper>",
        _ => "GroupBy"
    };

    /// <summary>True for a readable member of a supported type.</summary>
    public bool IsSupported => Property is not null && Kind != GroupKind.Unsupported;

    /// <summary>Resolved grouper binding (built-in, or the custom grouper's interface); null when a custom grouper is invalid.</summary>
    public GrouperBinding? Binding => IsCustom ? BindCustom(out _, out _) : BindBuiltIn();

    /// <summary>CLR type of <c>Group&lt;TItem, TValue&gt;.Value</c> for this member.</summary>
    public Type ValueType => Binding?.ValueType ?? typeof(string);

    /// <summary>The effective <c>OrderBy</c> (explicit or the default for the kind).</summary>
    public string EffectiveOrderBy => Attr.OrderBy ?? Kind switch
    {
        GroupKind.Bool or GroupKind.Date => GroupByAttributeBase.DefaultValueOrderBy,
        GroupKind.Custom => typeof(IComparable).IsAssignableFrom(ValueType)
            ? "Value"
            : GroupByAttributeBase.DefaultOrderBy,
        _ => GroupByAttributeBase.DefaultOrderBy
    };

    private GrouperBinding? BindBuiltIn()
    {
        return Kind switch
        {
            GroupKind.String => new GrouperBinding(typeof(IGrouper<string, string>), typeof(string), typeof(string),
                false),
            GroupKind.Strings => new GrouperBinding(typeof(IGrouper<string, string>), typeof(string), typeof(string),
                true),
            GroupKind.Bool => new GrouperBinding(typeof(IGrouper<bool, bool>), typeof(bool), typeof(bool), false),
            GroupKind.Date => new GrouperBinding(typeof(IGrouper<DateOnly, DateOnly>), typeof(DateOnly),
                typeof(DateOnly), false),
            _ => null
        };
    }

    /// <summary>The grouper object for the built-in kinds (custom groupers are created from DI).</summary>
    public object? CreateBuiltInGrouper()
    {
        return Kind switch
        {
            GroupKind.String or GroupKind.Strings => new StringGrouper(),
            GroupKind.Bool => new BoolGrouper(((GroupByFlagAttribute)Attr).TrueText,
                ((GroupByFlagAttribute)Attr).FalseText),
            GroupKind.Date => new DateGrouper(((GroupByDateAttribute)Attr).Period, ((GroupByDateAttribute)Attr).Format),
            _ => null
        };
    }

    /// <summary>
    ///     Matches the custom grouper's <c>IGrouper&lt;TValue, TGroupValue&gt;</c> interface(s) with the member type.
    ///     Returns null with a diagnostic id/message when the grouper is not usable.
    /// </summary>
    public GrouperBinding? BindCustom(out string? id, out string? error)
    {
        id = error = null;
        var grouper = Attr.GrouperType!;
        var interfaces = grouper.GetInterfaces()
            .Where(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IGrouper<,>)).ToList();
        if (grouper.IsAbstract || grouper.IsInterface || grouper.IsGenericTypeDefinition || !grouper.IsClass)
        {
            id = "BEVEL068";
            error = $"grouper '{grouper.FullName}' must be a non-abstract, non-generic class.";
            return null;
        }

        if (interfaces.Count == 0)
        {
            id = "BEVEL068";
            error = $"grouper '{grouper.FullName}' does not implement IGrouper<TValue, TGroupValue>.";
            return null;
        }

        var memberType = Nullable.GetUnderlyingType(MemberType) ?? MemberType;
        foreach (var iface in interfaces)
        {
            var input = iface.GetGenericArguments()[0];
            var inputUnder = Nullable.GetUnderlyingType(input) ?? input;
            if (inputUnder.IsAssignableFrom(memberType))
                return new GrouperBinding(iface, input, iface.GetGenericArguments()[1], false);
            var element = memberType == typeof(string) ? null : ElementType(memberType);
            if (element is not null && inputUnder.IsAssignableFrom(Nullable.GetUnderlyingType(element) ?? element))
                return new GrouperBinding(iface, input, iface.GetGenericArguments()[1], true);
        }

        id = "BEVEL069";
        var wanted = string.Join(" or ", interfaces.Select(static i => $"'{i.GetGenericArguments()[0].Name}'"));
        error =
            $"grouper '{grouper.Name}' categorizes {wanted}, which does not fit the member type '{MemberType.Name}' (or its element type).";
        return null;
    }

    private static Type? ElementType(Type t)
    {
        if (t.IsArray) return t.GetElementType();
        return t.GetInterfaces().Append(t)
            .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
    }

    public static GroupKind KindOf(Type t)
    {
        t = Nullable.GetUnderlyingType(t) ?? t;
        if (t == typeof(string)) return GroupKind.String;
        if (t == typeof(bool)) return GroupKind.Bool;
        if (t == typeof(DateOnly) || t == typeof(DateTime) || t == typeof(DateTimeOffset)) return GroupKind.Date;
        if (t == typeof(string[])) return GroupKind.Strings;
        if (t.IsGenericType && t.GetGenericArguments() is [var arg] && arg == typeof(string))
        {
            var def = t.GetGenericTypeDefinition();
            if (def == typeof(List<>) || def == typeof(IReadOnlyList<>) || def == typeof(IEnumerable<>))
                return GroupKind.Strings;
        }

        return GroupKind.Unsupported;
    }

    /// <summary>Finds the group members of <paramref name="type" /> (constructor parameters first, then properties).</summary>
    public static List<GroupMember> Discover(Type type)
    {
        return AttributeDeclarations.Discover<GroupByAttributeBase>(type)
            .Select(static r => new GroupMember(r.Name, r.Property, r.Property?.PropertyType ?? r.ParameterType!,
                r.Attributes[0], r.Attributes, r.Conflict))
            .ToList();
    }
}

/// <summary>Raised by group building with a diagnostic code.</summary>
internal sealed class GroupException(string id, string message) : Exception(DiagnosticLinks.Append(message, id))
{
    public string Id { get; } = id;
}

/// <summary>Builds the groups of one <see cref="GroupByAttributeBase" /> member from its parent dataset.</summary>
internal interface IGroupWarnings
{
    /// <summary>Warnings (BEVEL077) collected by the last load: merged spellings.</summary>
    IReadOnlyList<string> Warnings { get; }
}

internal sealed class GroupLoader<TItem, TValue> : IBevelDataLoader<IReadOnlyList<Group<TItem>>>, IGroupWarnings
    where TItem : class
{
    private readonly GrouperBinding _binding;
    private readonly MethodInfo _getGroups;
    private readonly object _grouper;
    private readonly string _keyMember;
    private readonly GroupMember _member;

    private readonly string _parent;
    private readonly List<string> _warnings = [];

    public GroupLoader(string parentDataset, string keyMember, GroupMember member, object grouper)
    {
        _parent = parentDataset;
        _keyMember = keyMember;
        _member = member;
        _binding = member.Binding!;
        _grouper = grouper;
        _getGroups = _binding.Interface.GetMethod("GetGroups")!;
    }

    public IReadOnlyList<string> Warnings => _warnings;

    public string Name => $"{_parent}.{_member.Attr.Name}";

    public Task<IReadOnlyList<Group<TItem>>> LoadAsync(BevelLoadContext context,
        CancellationToken cancellationToken = default)
    {
        var parent = context.Get<object>(_parent);
        if (parent is not IEnumerable<TItem> items)
            throw new GroupException("BEVEL062",
                $"Group dataset '{Name}': parent dataset '{_parent}' must be a list of {typeof(TItem).Name}.");

        var key = typeof(TItem).GetProperty(_keyMember,
            BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase)!;
        var seenKeys = new Dictionary<string, TItem>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        // Slug identity is case-insensitive, matching route matching (BevelRouteTemplate.Matches): "Foo" and "foo" are one URL.
        var groups =
            new Dictionary<string, (string Text, TValue Value, List<string> Keys, HashSet<string> Seen)>(StringComparer
                .OrdinalIgnoreCase);
        var order = new List<string>();
        var spellings = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        _warnings.Clear();

        foreach (var item in items)
        {
            var keyText = BevelReferences.KeyText(key.GetValue(item));
            if (keyText is null)
                throw new GroupException("BEVEL064",
                    $"Group dataset '{Name}': an item of '{_parent}' has an empty key member '{_keyMember}'. Keys must be unique and non-empty.");
            if (!seenKeys.TryAdd(keyText, item))
            {
                duplicates.Add(keyText);
                continue;
            }

            foreach (var element in Elements(_member.Property!.GetValue(item)))
            foreach (var k in Keys(element))
            {
                if (string.IsNullOrWhiteSpace(k.Text))
                    throw new GroupException("BEVEL070",
                        $"Group dataset '{Name}': grouper '{_grouper.GetType().Name}' returned an empty Text for value '{element}' (item '{keyText}').");
                var slug = string.IsNullOrWhiteSpace(k.Slug) ? BevelSlug.Slugify(k.Text) : k.Slug;
                if (!groups.TryGetValue(slug, out var g))
                {
                    g = (k.Text, k.Value, [], new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                    groups[slug] = g;
                    order.Add(slug);
                }
                else if (!_member.IsCustom)
                {
                    // Built-in text grouping merges spellings that share a slug. Differences in case or spacing are silent.
                    if (_member.Kind is GroupKind.String or GroupKind.Strings
                        && !string.Equals(Collapse(g.Text), Collapse(k.Text), StringComparison.OrdinalIgnoreCase))
                    {
                        if (!spellings.TryGetValue(slug, out var list)) spellings[slug] = list = [g.Text];
                        if (!list.Contains(k.Text, StringComparer.OrdinalIgnoreCase)) list.Add(k.Text);
                    }
                }
                else if (!SameValue(g.Value, k.Value))
                {
                    throw new GroupException("BEVEL071",
                        $"Group dataset '{Name}': grouper '{_grouper.GetType().Name}' returned the values '{g.Value}' and '{k.Value}' with the same slug '{slug}' (slugs are compared case-insensitively, like routes). Different values need different slugs.");
                }

                if (g.Seen.Add(keyText)) g.Keys.Add(keyText);
            }
        }

        if (duplicates.Count > 0)
            throw new GroupException("BEVEL064",
                $"Group dataset '{Name}': dataset '{_parent}' has duplicate values for key member '{_keyMember}': {string.Join(", ", duplicates.Select(static d => $"'{d}'"))}. Keys must be unique (case-insensitive).");

        foreach (var (slug, list) in spellings)
            _warnings.Add(
                $"Group '{Name}': the values {string.Join(", ", list.Select(static x => $"'{x}'"))} have the same slug '{slug}' and were merged into one group named '{groups[slug].Text}'. " +
                "Use one spelling, or [GroupBy<TGrouper>] with your own slugs.");

        var result = new List<Group<TItem, TValue>>(order.Count);
        foreach (var slug in order)
        {
            var (text, value, keys, _) = groups[slug];
            result.Add(new Group<TItem, TValue>
            {
                Text = text,
                Slug = slug,
                Value = value,
                Keys = keys,
                Items = keys.Select(k => seenKeys[k]).ToList()
            });
        }

        var sorted = BevelOrdering.Apply(typeof(Group<TItem, TValue>), result, _member.EffectiveOrderBy, Name)
            .Cast<Group<TItem>>().ToList();
        return Task.FromResult<IReadOnlyList<Group<TItem>>>(sorted);
    }

    /// <summary>The values of the raw member value that are handed to the grouper (null elements are skipped).</summary>
    private IEnumerable<object> Elements(object? raw)
    {
        if (raw is null) yield break;
        if (!_binding.Many)
        {
            yield return Normalize(raw);
            yield break;
        }

        foreach (var e in (IEnumerable)raw)
            if (e is not null)
                yield return Normalize(e);
    }

    // Built-in date members accept DateTime/DateTimeOffset: the date component as written, no time-zone conversion.
    private object Normalize(object value)
    {
        return !_member.IsCustom && _member.Kind == GroupKind.Date
            ? value switch
            {
                DateTime dt => DateOnly.FromDateTime(dt),
                DateTimeOffset dto => DateOnly.FromDateTime(dto.DateTime),
                _ => value
            }
            : value;
    }

    private IEnumerable<GroupKey<TValue>> Keys(object element)
    {
        try
        {
            return ((IEnumerable<GroupKey<TValue>>)_getGroups.Invoke(_grouper, [element])!).ToList();
        }
        catch (Exception ex) when (ex is not GroupException)
        {
            var inner = ex is TargetInvocationException { InnerException: { } i } ? i : ex;
            throw new GroupException("BEVEL072",
                $"Group dataset '{Name}': grouper '{_grouper.GetType().Name}' threw for value '{element}': {inner.Message}");
        }
    }

    private static string Collapse(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    // Strings compare case-insensitively ("Razor" and "razor" are one group); everything else by Equals.
    private static bool SameValue(TValue a, TValue b)
    {
        return a is string x && b is string y
            ? string.Equals(x, y, StringComparison.OrdinalIgnoreCase)
            : EqualityComparer<TValue>.Default.Equals(a, b);
    }
}
