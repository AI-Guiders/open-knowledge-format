namespace OpenKnowledgeFormat;

/// <summary>
/// Time range for <c>usage_count</c> credibility signals (OKF v0.3 §5.1).
/// </summary>
public sealed record UsageWindow
{
    public string? From { get; init; }

    public string? To { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>
/// Provenance source entry recording material a concept derives from (OKF v0.3 §5.1).
/// </summary>
public sealed record SourceEntry
{
    public string? Id { get; init; }

    public string? Resource { get; init; }

    public string? Title { get; init; }

    public string? Author { get; init; }

    public long? UsageCount { get; init; }

    public string? LastModified { get; init; }

    public UsageWindow? UsageWindow { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>
/// Generation event recording how current content was produced (OKF v0.3 §5.2).
/// </summary>
public sealed record GeneratedEvent
{
    public string? By { get; init; }

    public string? At { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>
/// Verification event recording who or what confirmed a concept (OKF v0.3 §5.2–§5.3).
/// </summary>
public sealed record VerifiedEvent
{
    public string? By { get; init; }

    public string? At { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>
/// Typed parameter hole for an <c>Attested Computation</c> (OKF v0.3 §10.2).
/// </summary>
public sealed record ParameterDefinition
{
    public string? Name { get; init; }

    public string? Type { get; init; }

    public bool? Required { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>
/// Execution specification for an <c>Attested Computation</c> (OKF v0.3 §10.2).
/// </summary>
public sealed record ExecutorSpec
{
    public string? Resource { get; init; }

    public IReadOnlyList<string>? Receipt { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>
/// Deterministic attester specification for an <c>Attested Computation</c> (OKF v0.3 §10.2).
/// </summary>
public sealed record AttesterSpec
{
    public string? Resource { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}
