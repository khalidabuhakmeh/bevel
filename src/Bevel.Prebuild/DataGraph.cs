using System.Collections;
using System.Reflection;

namespace Bevel.Prebuild;

/// <summary>A prebuild graph diagnostic in MSBuild canonical format.</summary>
public sealed record BevelDiagnostic(
    string Id,
    bool IsError,
    string Message,
    string? File = null,
    int Line = 0,
    int Column = 0)
{
    /// <summary>True when <paramref name="message" /> already is an MSBuild canonical diagnostic line.</summary>
    public static bool IsCanonical(string message)
    {
        return CanonicalPattern.IsMatch(message);
    }

    private static readonly System.Text.RegularExpressions.Regex CanonicalPattern = new(
        @"^(BevelPrebuild|.+?(\(\d+,\d+\))?): (warning|error) [^\s:]+: ",
        System.Text.RegularExpressions.RegexOptions.Compiled |
        System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public override string ToString()
    {
        var severity = IsError ? "error" : "warning";
        var message = DiagnosticLinks.Append(Message, Id);
        if (File is null) return $"BevelPrebuild: {severity} {Id}: {message}";
        return Line <= 0
            ? $"{File}: {severity} {Id}: {message}"
            : $"{File}({Line},{Math.Max(Column, 1)}): {severity} {Id}: {message}";
    }
}

/// <summary>Raised when the dataset graph is invalid. Carries every problem found.</summary>
public sealed class BevelDataGraphException : Exception
{
    public BevelDataGraphException(IReadOnlyList<BevelDiagnostic> diagnostics)
        : base(string.Join(Environment.NewLine, diagnostics.Select(static d => d.ToString())))
    {
        Diagnostics = diagnostics;
    }

    public IReadOnlyList<BevelDiagnostic> Diagnostics { get; }
}

/// <summary>A dataset generated from a [Group] member of <see cref="ItemType" /> items of <see cref="ParentDataset" />.</summary>
internal sealed record GroupInfo(
    string ParentDataset,
    Type ItemType,
    string TypeName,
    string KeyMember,
    Type ValueType,
    string Member)
{
    /// <summary>Name of the generated static container class: <c>{ItemType}Groups</c>.</summary>
    public string Container => ItemType.Name + "Groups";

    /// <summary>Name of the item type's property or constructor parameter that carries the attribute.</summary>
    public string? PropertyName { get; init; }
}

internal sealed record GraphNode(
    string Name,
    IBevelDataLoader? Instance,
    int Order,
    bool HasOrder,
    string[] DependsOn,
    IReadOnlyList<BevelRefMember> References,
    Type? DeclaringType,
    Type? ItemType,
    bool? IsCollection,
    bool PreResolved)
{
    /// <summary>Set when this node is the group dataset of a [Group] member.</summary>
    public GroupInfo? Group { get; init; }

    public IEnumerable<string> AllDependencies
        => DependsOn.Concat(References.Select(static r => r.Attr.Dataset)).Distinct(StringComparer.OrdinalIgnoreCase);
}

internal sealed record GraphPlan(
    IReadOnlyList<IReadOnlyList<GraphNode>> Layers,
    IReadOnlyList<BevelDiagnostic> Warnings)
{
    public IEnumerable<GraphNode> Ordered => Layers.SelectMany(static l => l);
}

internal static class DataGraph
{
    private const int MaxCycles = 1000;

    public static GraphPlan Build(IReadOnlyList<GraphNode> nodes,
        Func<Type?, (string? File, int Line, int Col)?> locate)
    {
        var errors = new List<BevelDiagnostic>();

        BevelDiagnostic Diag(string id, bool isError, string message, Type? at)
        {
            var loc = at is null ? null : locate(at);
            return loc is { File: not null } l
                ? new BevelDiagnostic(id, isError, message, l.File, l.Line, l.Col)
                : new BevelDiagnostic(id, isError, message);
        }

        string Declared(GraphNode n)
        {
            return n.DeclaringType is null ? "bevel.json" : n.DeclaringType.FullName ?? n.DeclaringType.Name;
        }

        // BEVEL012 duplicates
        var byName = new Dictionary<string, GraphNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in nodes.GroupBy(static n => n.Name, StringComparer.OrdinalIgnoreCase))
        {
            var list = group.ToList();
            byName[group.Key] = list[0];
            if (list.Count > 1)
                errors.Add(Diag("BEVEL012", true,
                    $"Duplicate dataset name '{group.Key}' declared by: {string.Join(", ", list.Select(Declared))}. " +
                    "Rename one dataset (the [DataSource] name, or [DataSet(\"Name\")] on a loader).",
                    list.Select(static n => n.DeclaringType).FirstOrDefault(static t => t is not null)));
        }

        var known = byName.Keys.OrderBy(static k => k, StringComparer.OrdinalIgnoreCase).ToList();

        // BEVEL010 unknown dependencies, BEVEL013 invalid references
        foreach (var node in nodes.Where(static n => !n.PreResolved)
                     .OrderBy(static n => n.Name, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var dep in node.DependsOn.Concat(node.References.Select(static r => r.Attr.Dataset))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (byName.ContainsKey(dep)) continue;
                var suggestion = Suggest(dep, known);
                errors.Add(Diag("BEVEL010", true,
                    $"Dataset '{node.Name}' (declared by {Declared(node)}) depends on unknown dataset '{dep}'." +
                    (suggestion is null ? "" : $" Did you mean '{suggestion}'?") +
                    " Declare a dataset with that name, fix the name, or remove the dependency.",
                    node.DeclaringType));
            }

            foreach (var r in node.References)
            {
                if (!byName.TryGetValue(r.Attr.Dataset, out var target) || target.PreResolved) continue;
                if (target.IsCollection == false)
                    errors.Add(Diag("BEVEL013", true,
                        $"Dataset '{node.Name}' (declared by {Declared(node)}): [Reference] on '{r.Member}' targets dataset '{r.Attr.Dataset}', which is not a collection. " +
                        "References resolve items by key, so the referenced loader must produce a list.",
                        node.DeclaringType));
                else if (target.ItemType is { } item && !HasMember(item, r.Attr.Key))
                    errors.Add(Diag("BEVEL013", true,
                        $"Dataset '{node.Name}' (declared by {Declared(node)}): [Reference] on '{r.Member}' uses Key '{r.Attr.Key}', which does not exist on '{item.Name}' (items of dataset '{r.Attr.Dataset}'). " +
                        "Fix the Key, or add that member to the referenced type.",
                        node.DeclaringType));
            }
        }

        // BEVEL094: [Reference] to the dataset that owns the item type. Reported here instead of BEVEL011.
        foreach (var node in nodes.Where(static n => !n.PreResolved)
                     .OrderBy(static n => n.Name, StringComparer.OrdinalIgnoreCase))
        foreach (var r in node.References.Where(r =>
                     string.Equals(r.Attr.Dataset, node.Name, StringComparison.OrdinalIgnoreCase)))
        {
            var key = r.Attr.Key;
            var owner = node.ItemType?.Name ?? node.Name;
            var inst = char.ToLowerInvariant(owner[0]) + owner[1..];
            var example = r.IsCollection
                ? $"'string[] {r.Member}{key}s') and look the items up when the page renders, for example: Data.{node.Name}.Where(p => {inst}.{r.Member}{key}s.Contains(p.{key}))"
                : $"'string? {r.Member}{key}') and look the item up when the page renders, for example: Data.{node.Name}.FirstOrDefault(p => p.{key} == {inst}.{r.Member}{key})";
            errors.Add(Diag("BEVEL094", true,
                $"Dataset '{node.Name}': [Reference(\"{r.Attr.Dataset}\")] on '{owner}.{r.Member}' points at its own dataset. " +
                "Bevel does not resolve references within one dataset, because items would have to exist before they are built. " +
                $"Store the keys instead (for example {example}. " +
                $"Mark the key with [Unique] so each lookup finds one item.",
                node.ItemType ?? node.DeclaringType));
        }

        // BEVEL011: one error per strongly connected component that contains a cycle.
        var real = byName.Values.Where(static n => !n.PreResolved)
            .OrderBy(static n => n.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var adj = real.ToDictionary(
            static n => n.Name,
            n => n.AllDependencies.Where(d => byName.TryGetValue(d, out var t) && !t.PreResolved
                                                                               && !(string.Equals(d, n.Name,
                                                                                       StringComparison
                                                                                           .OrdinalIgnoreCase)
                                                                                   && !n.DependsOn.Contains(d,
                                                                                       StringComparer
                                                                                           .OrdinalIgnoreCase)))
                .Select(d => byName[d].Name)
                .OrderBy(static d => d, StringComparer.OrdinalIgnoreCase).ToList(),
            StringComparer.OrdinalIgnoreCase);

        foreach (var scc in StronglyConnected(real.Select(static n => n.Name).ToList(), adj))
        {
            if (scc.Count == 1 && !adj[scc[0]].Contains(scc[0], StringComparer.OrdinalIgnoreCase)) continue;
            var cycles = Cycles(scc, adj, out var total);
            var shown = cycles.Take(10).Select(static c => string.Join(" -> ", c.Append(c[0]))).ToList();
            var more = total - shown.Count;
            var cycleText = string.Join("; ", shown) +
                            (more > 0 ? $"; ...and {more}{(total >= MaxCycles ? "+" : "")} more" : "");
            errors.Add(Diag("BEVEL011", true,
                $"Circular dataset dependency among: {string.Join(", ", scc)}. Cycles: {cycleText}. " +
                "Break the cycle by: extracting the shared data into a new dataset both can depend on; inverting the dependency so only one side reads the other; " +
                "merging the loaders into one; or computing the derived value in the Razor component instead.",
                byName[scc[0]].DeclaringType));
        }

        if (errors.Count > 0) throw new BevelDataGraphException(errors);

        // Layered Kahn: Order is only a tie-breaker inside a layer, then name.
        var pending = byName.Values.Where(static n => !n.PreResolved).ToList();
        var done = new HashSet<string>(byName.Values.Where(static n => n.PreResolved).Select(static n => n.Name),
            StringComparer.OrdinalIgnoreCase);
        var layers = new List<IReadOnlyList<GraphNode>>();
        while (pending.Count > 0)
        {
            var ready = pending
                .Where(n => n.AllDependencies.All(d => done.Contains(d)))
                .OrderBy(static n => n.Order)
                .ThenBy(static n => n.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            layers.Add(ready);
            foreach (var r in ready)
            {
                done.Add(r.Name);
                pending.Remove(r);
            }
        }

        var warnings = new List<BevelDiagnostic>();
        foreach (var n in layers.SelectMany(static l => l))
        foreach (var dep in n.AllDependencies.OrderBy(static d => d, StringComparer.OrdinalIgnoreCase))
            if (byName.TryGetValue(dep, out var d) && !d.PreResolved && n.HasOrder && d.HasOrder && n.Order < d.Order)
                warnings.Add(Diag("BEVEL020", false,
                    $"Dataset '{n.Name}' (Order {n.Order}) depends on '{d.Name}' (Order {d.Order}); the Order hint was overridden by the dependency graph, so '{d.Name}' runs first.",
                    n.DeclaringType));

        return new GraphPlan(layers, warnings);
    }

    /// <summary>Tarjan SCC. Components are returned sorted by first member; members sorted.</summary>
    private static List<List<string>> StronglyConnected(List<string> nodes, Dictionary<string, List<string>> adj)
    {
        var cmp = StringComparer.OrdinalIgnoreCase;
        var index = new Dictionary<string, int>(cmp);
        var low = new Dictionary<string, int>(cmp);
        var onStack = new HashSet<string>(cmp);
        var stack = new Stack<string>();
        var result = new List<List<string>>();
        var counter = 0;

        void Visit(string v)
        {
            index[v] = low[v] = counter++;
            stack.Push(v);
            onStack.Add(v);
            foreach (var w in adj[v])
                if (!index.TryGetValue(w, out var value))
                {
                    Visit(w);
                    low[v] = Math.Min(low[v], low[w]);
                }
                else if (onStack.Contains(w))
                {
                    low[v] = Math.Min(low[v], value);
                }

            if (low[v] == index[v])
            {
                var comp = new List<string>();
                string w;
                do
                {
                    w = stack.Pop();
                    onStack.Remove(w);
                    comp.Add(w);
                } while (!cmp.Equals(w, v));

                comp.Sort(cmp);
                result.Add(comp);
            }
        }

        foreach (var n in nodes.OrderBy(static n => n, cmp))
            if (!index.ContainsKey(n))
                Visit(n);
        return result.OrderBy(static c => c[0], cmp).ToList();
    }

    /// <summary>Elementary cycles inside one SCC, each starting at its smallest node, in deterministic order.</summary>
    private static List<List<string>> Cycles(List<string> members, Dictionary<string, List<string>> adj, out int total)
    {
        var cmp = StringComparer.OrdinalIgnoreCase;
        var rank = members.Select((m, i) => (m, i)).ToDictionary(static x => x.m, static x => x.i, cmp);
        var found = new List<List<string>>();
        var count = 0;
        var path = new List<string>();
        var visited = new HashSet<string>(cmp);

        void Walk(string start, string v)
        {
            foreach (var w in adj[v])
            {
                if (count >= MaxCycles || !rank.TryGetValue(w, out var rw) || rw < rank[start]) continue;
                if (cmp.Equals(w, start))
                {
                    count++;
                    if (found.Count < 10) found.Add([.. path]);
                }
                else if (visited.Add(w))
                {
                    path.Add(w);
                    Walk(start, w);
                    path.RemoveAt(path.Count - 1);
                    visited.Remove(w);
                }
            }
        }

        foreach (var s in members)
        {
            path.Clear();
            path.Add(s);
            visited.Clear();
            visited.Add(s);
            Walk(s, s);
        }

        total = count;
        return found;
    }

    public static string Describe(GraphPlan plan, IEnumerable<string> preResolved)
    {
        var parts = new List<string>();
        var pre = preResolved.OrderBy(static n => n, StringComparer.OrdinalIgnoreCase).ToList();
        if (pre.Count > 0) parts.Add($"[{string.Join(", ", pre)}]");
        parts.AddRange(plan.Layers.Select(static l => $"[{string.Join(", ", l.Select(static n => n.Name))}]"));
        return "data graph: " + string.Join(" -> ", parts);
    }

    public static (Type? Item, bool? IsCollection) InspectLoaderType(Type loader)
    {
        var iface = loader.GetInterfaces()
            .FirstOrDefault(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IBevelDataLoader<>));
        if (iface is null) return (null, null);
        var t = iface.GetGenericArguments()[0];
        if (t != typeof(string) && typeof(IEnumerable).IsAssignableFrom(t))
        {
            var elem = t.IsArray
                ? t.GetElementType()
                : t.GetInterfaces().Append(t)
                    .FirstOrDefault(static i =>
                        i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
                    ?.GetGenericArguments()[0];
            return (elem, true);
        }

        return (t, false);
    }

    private static bool HasMember(Type t, string key)
    {
        return t.GetProperty(key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is not null
               || t.GetField(key, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase) is not null;
    }

    private static string? Suggest(string name, IReadOnlyList<string> known)
    {
        // "Tags" -> "Posts.Tags": a group dataset is named after its parent.
        var qualified = known.FirstOrDefault(k => k.EndsWith("." + name, StringComparison.OrdinalIgnoreCase));
        if (qualified is not null) return qualified;
        string? best = null;
        var bestDist = int.MaxValue;
        foreach (var k in known)
        {
            var d = Distance(name.ToLowerInvariant(), k.ToLowerInvariant());
            if (d < bestDist)
            {
                best = k;
                bestDist = d;
            }
        }

        return best is not null && bestDist <= Math.Max(2, name.Length / 3) ? best : null;
    }

    private static int Distance(string a, string b)
    {
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var cur = new int[b.Length + 1];
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            prev = cur;
        }

        return prev[b.Length];
    }
}
