using System.Collections;

namespace OpenKnowledgeFormat;

/// <summary>
/// Directed dependency graph over OKF concept documents (e.g., via <c>depends_on</c> frontmatter extension).
/// </summary>
public sealed class ConceptGraph
{
    private readonly IReadOnlyDictionary<string, ConceptDocument> _nodes;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _dependencies;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> _dependents;

    private ConceptGraph(
        IReadOnlyDictionary<string, ConceptDocument> nodes,
        IReadOnlyDictionary<string, IReadOnlyList<string>> dependencies,
        IReadOnlyDictionary<string, IReadOnlyList<string>> dependents)
    {
        _nodes = nodes;
        _dependencies = dependencies;
        _dependents = dependents;
    }

    public IReadOnlyDictionary<string, ConceptDocument> Nodes => _nodes;

    public IReadOnlyList<string> GetDependencies(string relativePath) =>
        _dependencies.TryGetValue(BundleContent.NormalizeRelative(relativePath), out var list) ? list : [];

    public IReadOnlyList<string> GetDependents(string relativePath) =>
        _dependents.TryGetValue(BundleContent.NormalizeRelative(relativePath), out var list) ? list : [];

    /// <summary>
    /// Builds a dependency graph from parsed concept documents using the specified frontmatter extension key
    /// (default: <c>depends_on</c>) or a custom dependency extractor.
    /// </summary>
    public static ConceptGraph Build(
        IEnumerable<KeyValuePair<string, ConceptDocument>> documents,
        string dependencyKey = "depends_on",
        Func<ConceptDocument, IEnumerable<string>>? dependencySelector = null)
    {
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentException.ThrowIfNullOrWhiteSpace(dependencyKey);

        var nodes = new Dictionary<string, ConceptDocument>(StringComparer.Ordinal);
        foreach (var kv in documents)
        {
            nodes[BundleContent.NormalizeRelative(kv.Key)] = kv.Value;
        }

        var extractor = dependencySelector ?? (doc => ExtractStringList(doc.Frontmatter?.Extensions, dependencyKey));
        var deps = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var rev = nodes.Keys.ToDictionary(k => k, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var (path, doc) in nodes.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            var rawDeps = extractor(doc)
                .Select(BundleContent.NormalizeRelative)
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            foreach (var dep in rawDeps)
            {
                if (!nodes.ContainsKey(dep))
                {
                    throw new InvalidOperationException($"Missing dependency '{dep}' referenced by '{path}'.");
                }

                rev[dep].Add(path);
            }

            deps[path] = rawDeps;
        }

        var dependents = rev.ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyList<string>)kv.Value.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            StringComparer.Ordinal);

        return new ConceptGraph(nodes, deps, dependents);
    }

    /// <summary>
    /// Returns a deterministic topological ordering (Kahn's algorithm) for the selected subset of nodes.
    /// Throws <see cref="InvalidOperationException"/> if a cycle is detected.
    /// </summary>
    public IReadOnlyList<string> TopologicalOrder(Func<string, ConceptDocument, bool>? predicate = null)
    {
        var selected = _nodes
            .Where(kv => predicate is null || predicate(kv.Key, kv.Value))
            .Select(kv => kv.Key)
            .ToHashSet(StringComparer.Ordinal);

        var inDegree = new Dictionary<string, int>(StringComparer.Ordinal);
        var adj = selected.ToDictionary(k => k, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var node in selected)
        {
            var deg = 0;
            foreach (var dep in _dependencies[node])
            {
                if (selected.Contains(dep))
                {
                    adj[dep].Add(node);
                    deg++;
                }
            }

            inDegree[node] = deg;
        }

        var queue = new SortedSet<string>(
            inDegree.Where(kv => kv.Value == 0).Select(kv => kv.Key),
            StringComparer.Ordinal);

        var ordered = new List<string>(selected.Count);
        while (queue.Count > 0)
        {
            var current = queue.Min!;
            queue.Remove(current);
            ordered.Add(current);

            foreach (var next in adj[current])
            {
                var nextDeg = inDegree[next] - 1;
                inDegree[next] = nextDeg;
                if (nextDeg == 0)
                {
                    queue.Add(next);
                }
            }
        }

        if (ordered.Count != selected.Count)
        {
            var cycleNodes = selected.Except(ordered, StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal);
            throw new InvalidOperationException($"Cycle detected in concept dependency graph: {string.Join(", ", cycleNodes)}.");
        }

        return ordered;
    }

    private static IEnumerable<string> ExtractStringList(IReadOnlyDictionary<string, object?>? extensions, string key)
    {
        if (extensions is null || !extensions.TryGetValue(key, out var value) || value is null)
        {
            yield break;
        }

        if (value is string s)
        {
            yield return s;
            yield break;
        }

        if (value is IEnumerable seq)
        {
            foreach (var item in seq)
            {
                if (item is not null)
                {
                    var text = item.ToString();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        yield return text;
                    }
                }
            }
        }
    }
}
