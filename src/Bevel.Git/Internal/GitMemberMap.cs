using System.Collections.Concurrent;
using System.Reflection;

namespace Bevel.Git.Internal;

internal enum GitMemberKind
{
    Created,
    LastModified,
    Commit,
    Contributors
}

internal enum GitMemberShape
{
    DateTimeOffsetNullable,
    DateTimeOffsetValue,
    DateTimeNullable,
    String,
    ContributorList,
    ContributorArray,
    NameList,
    NameArray
}

internal sealed record GitMember(PropertyInfo Property, GitMemberKind Kind, GitMemberShape Shape, bool Overwrite);

/// <summary>The marked members of one item type, validated once per type.</summary>
internal sealed class GitMemberMap
{
    private static readonly ConcurrentDictionary<Type, GitMemberMap> Cache = new();

    private GitMemberMap(Type type)
    {
        Type = type;
    }

    public Type Type { get; }
    public List<GitMember> Members { get; } = [];
    public List<string> Errors { get; } = [];
    public PropertyInfo? SourcePath { get; private set; }
    public MethodInfo? Clone { get; private set; }
    public bool HasContributors { get; private set; }

    public GitFields Fields => HasContributors ? GitFields.Dates | GitFields.Contributors : GitFields.Dates;

    public static GitMemberMap For(Type type)
    {
        return Cache.GetOrAdd(type, static t => Build(t));
    }

    private static GitMemberMap Build(Type type)
    {
        var map = new GitMemberMap(type);
        var name = $"GitMetadata<{type.Name}>";
        map.SourcePath = type.GetProperty("SourcePath", BindingFlags.Public | BindingFlags.Instance, null,
            typeof(string), Type.EmptyTypes, null);
        if (map.SourcePath is not { CanRead: true })
        {
            map.SourcePath = null;
            map.Errors.Add(
                $"{name}: '{type.Name}' has no readable string property 'SourcePath'. Git data is looked up by the item's source file; add 'string SourcePath' (Markdown datasets and file-per-item datasets fill it).");
        }

        // Attributes on positional record parameters stay on the parameter, so look there too.
        var parameters = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .SelectMany(static c => c.GetParameters())
            .Where(static p => p.Name is not null)
            .ToList();

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (prop.GetIndexParameters().Length > 0) continue;
            var attr = prop.GetCustomAttribute<GitMemberAttribute>(true) ?? parameters
                .Where(p => string.Equals(p.Name, prop.Name, StringComparison.OrdinalIgnoreCase))
                .Select(static p => p.GetCustomAttribute<GitMemberAttribute>(true))
                .FirstOrDefault(static a => a is not null);
            if (attr is null) continue;

            var kind = attr switch
            {
                GitCreatedAttribute => GitMemberKind.Created,
                GitLastModifiedAttribute => GitMemberKind.LastModified,
                GitCommitAttribute => GitMemberKind.Commit,
                GitContributorsAttribute => GitMemberKind.Contributors,
                _ => (GitMemberKind?)null
            };
            if (kind is null) continue;

            var marker = "[" + attr.GetType().Name.Replace("Attribute", "") + "]";
            var shape = ShapeOf(prop.PropertyType, kind.Value);
            if (shape is null)
            {
                map.Errors.Add(
                    $"{name}: member '{prop.Name}' is marked {marker} but has type '{Pretty(prop.PropertyType)}'. Supported: {Supported(kind.Value)}.");
                continue;
            }

            if (prop.SetMethod is not { IsPublic: true })
            {
                map.Errors.Add(
                    $"{name}: member '{prop.Name}' is marked {marker} but has no public setter or init accessor.");
                continue;
            }

            map.Members.Add(new GitMember(prop, kind.Value, shape.Value, attr.Overwrite));
            if (kind == GitMemberKind.Contributors) map.HasContributors = true;
        }

        if (map.Members.Count == 0 && map.Errors.Count == 0)
            map.Errors.Add(
                $"{name}: no members are marked. Mark members with [GitCreated], [GitLastModified], [GitCommit] or [GitContributors]; git data is only applied to marked members.");

        if (!type.IsValueType)
            map.Clone = type.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                null, Type.EmptyTypes, null);
        return map;
    }

    private static GitMemberShape? ShapeOf(Type t, GitMemberKind kind)
    {
        switch (kind)
        {
            case GitMemberKind.Created:
            case GitMemberKind.LastModified:
                if (t == typeof(DateTimeOffset?)) return GitMemberShape.DateTimeOffsetNullable;
                if (t == typeof(DateTimeOffset)) return GitMemberShape.DateTimeOffsetValue;
                if (t == typeof(DateTime?)) return GitMemberShape.DateTimeNullable;
                return null;
            case GitMemberKind.Commit:
                return t == typeof(string) ? GitMemberShape.String : null;
            default:
                if (t == typeof(IReadOnlyList<GitContributor>)) return GitMemberShape.ContributorList;
                if (t == typeof(GitContributor[])) return GitMemberShape.ContributorArray;
                if (t == typeof(IReadOnlyList<string>)) return GitMemberShape.NameList;
                if (t == typeof(string[])) return GitMemberShape.NameArray;
                return null;
        }
    }

    private static string Supported(GitMemberKind kind)
    {
        return kind switch
        {
            GitMemberKind.Created or GitMemberKind.LastModified => "DateTimeOffset?, DateTimeOffset, DateTime?",
            GitMemberKind.Commit => "string?",
            _ => "IReadOnlyList<GitContributor>, GitContributor[], IReadOnlyList<string>, string[]"
        };
    }

    private static string Pretty(Type t)
    {
        if (Nullable.GetUnderlyingType(t) is { } u) return Pretty(u) + "?";
        if (!t.IsGenericType) return t.Name;
        return t.Name[..t.Name.IndexOf('`')] + "<" + string.Join(", ", t.GetGenericArguments().Select(Pretty)) + ">";
    }
}
