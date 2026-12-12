using OpenKnowledgeFormat.Serialization;

namespace OpenKnowledgeFormat;

/// <summary>
/// Immutable typed OKF v0.3 concept frontmatter (§4.1, §5, §10) with lossless extension preservation (§4.1).
/// </summary>
public sealed record Frontmatter
{
    /// <summary>Required for concepts (§4.1).</summary>
    public string? Type { get; init; }

    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? Resource { get; init; }

    public IReadOnlyList<string>? Tags { get; init; }

    public IReadOnlyList<SourceEntry>? Sources { get; init; }

    public UsageWindow? UsageWindow { get; init; }

    public GeneratedEvent? Generated { get; init; }

    public IReadOnlyList<VerifiedEvent>? Verified { get; init; }

    public string? Status { get; init; }

    public string? SupersededBy { get; init; }

    public string? StaleAfter { get; init; }

    // §10 Attested Computation fields
    public string? Runtime { get; init; }

    public IReadOnlyList<ParameterDefinition>? Parameters { get; init; }

    public string? Computation { get; init; }

    public ExecutorSpec? Executor { get; init; }

    public AttesterSpec? Attester { get; init; }

    /// <summary>Legacy OKF v0.1 timestamp fallback (Appendix B.1) when <see cref="Generated"/> is absent.</summary>
    public string? Timestamp { get; init; }

    /// <summary>
    /// Extension keys preserved verbatim across read/write (§4.1, §11.2).
    /// </summary>
    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }

    /// <summary>
    /// Projects extension keys into a typed profile object <typeparamref name="TProfile"/> using <c>SharpYaml</c>.
    /// </summary>
    public TProfile? GetExtension<TProfile>() where TProfile : class
        => FrontmatterYamlSerializer.DeserializeExtension<TProfile>(Extensions);

    /// <summary>
    /// Attempts to project extension keys into <typeparamref name="TProfile"/>.
    /// </summary>
    public bool TryGetExtension<TProfile>(out TProfile? profile) where TProfile : class
    {
        profile = GetExtension<TProfile>();
        return profile is not null;
    }

    /// <summary>
    /// Returns a new <see cref="Frontmatter"/> with typed profile properties merged into <see cref="Extensions"/>
    /// without mutating this instance or discarding unrelated extension keys.
    /// </summary>
    public Frontmatter WithExtension<TProfile>(TProfile profile) where TProfile : class
    {
        ArgumentNullException.ThrowIfNull(profile);
        var updated = FrontmatterYamlSerializer.MergeExtensionCopy(Extensions, profile);
        return this with { Extensions = updated };
    }

    /// <summary>Reads a single raw extension key.</summary>
    public object? GetExtensionValue(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return Extensions is not null && Extensions.TryGetValue(key, out var value) ? value : null;
    }

    /// <summary>Returns a new <see cref="Frontmatter"/> with a single raw extension key added, updated, or removed.</summary>
    public Frontmatter WithExtensionValue(string key, object? value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var next = Extensions is null
            ? new Dictionary<string, object?>(StringComparer.Ordinal)
            : new Dictionary<string, object?>(Extensions, StringComparer.Ordinal);

        if (value is null)
        {
            next.Remove(key);
        }
        else
        {
            next[key] = value;
        }

        return this with { Extensions = next.Count == 0 ? null : next };
    }
}
