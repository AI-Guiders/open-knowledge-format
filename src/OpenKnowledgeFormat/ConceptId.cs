using System.Text.RegularExpressions;

namespace OpenKnowledgeFormat;

/// <summary>
/// Concept identifier: the path of a concept document within a bundle without the <c>.md</c> suffix (OKF v0.3 §2).
/// Segments are separated by <c>/</c>.
/// </summary>
public readonly partial record struct ConceptId : IComparable<ConceptId>
{
    private static readonly Regex SegmentRegex = CreateSegmentRegex();

    private ConceptId(string value, IReadOnlyList<string> segments)
    {
        Value = value;
        Segments = segments;
    }

    /// <summary>Normalized POSIX-style identifier without <c>.md</c>, e.g. <c>tables/orders</c>.</summary>
    public string Value { get; }

    /// <summary>Individual path segments of the identifier.</summary>
    public IReadOnlyList<string> Segments { get; }

    /// <summary>True when initialized to a valid non-empty identifier.</summary>
    public bool IsDefault => string.IsNullOrEmpty(Value);

    public static ConceptId Parse(string value)
    {
        if (!TryParse(value, out var id))
        {
            throw new ArgumentException($"Invalid OKF concept id: '{value}'.", nameof(value));
        }

        return id;
    }

    public static bool TryParse(string? value, out ConceptId result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Replace('\\', '/').Trim('/');
        if (normalized.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[..^3];
        }

        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        foreach (var part in parts)
        {
            if (part is "." or ".." || !SegmentRegex.IsMatch(part))
            {
                return false;
            }
        }

        result = new ConceptId(string.Join('/', parts), parts);
        return true;
    }

    public static ConceptId FromRelativePath(string relativePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        return Parse(relativePath);
    }

    public static ConceptId FromFilePath(string bundleRoot, string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var rel = Path.GetRelativePath(Path.GetFullPath(bundleRoot), Path.GetFullPath(filePath));
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel))
        {
            throw new ArgumentException($"Path '{filePath}' is outside bundle root '{bundleRoot}'.", nameof(filePath));
        }

        return Parse(rel);
    }

    /// <summary>Returns the bundle-relative file path with the <c>.md</c> suffix (POSIX <c>/</c>).</summary>
    public string ToRelativeFilePath() => IsDefault ? string.Empty : $"{Value}.md";

    /// <summary>Resolves the full filesystem path under <paramref name="bundleRoot"/>.</summary>
    public string ToFullPath(string bundleRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleRoot);
        if (IsDefault)
        {
            throw new InvalidOperationException("Cannot resolve an uninitialized ConceptId.");
        }

        var combined = bundleRoot;
        for (var i = 0; i < Segments.Count - 1; i++)
        {
            combined = Path.Combine(combined, Segments[i]);
        }

        return Path.Combine(combined, $"{Segments[^1]}.md");
    }

    public int CompareTo(ConceptId other) =>
        string.Compare(Value, other.Value, StringComparison.Ordinal);

    public override string ToString() => Value ?? string.Empty;

    [GeneratedRegex(@"^[^\s/\\]+$", RegexOptions.CultureInvariant)]
    private static partial Regex CreateSegmentRegex();
}
