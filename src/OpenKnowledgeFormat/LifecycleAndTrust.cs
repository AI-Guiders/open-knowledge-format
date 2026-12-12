namespace OpenKnowledgeFormat;

/// <summary>Trust tier calculated from current verification events (OKF v0.3 §5.3).</summary>
public enum TrustTier
{
    Unverified = 0,
    MachineConfirmed = 1,
    HumanReviewed = 2,
}

/// <summary>Lifecycle status of a concept (OKF v0.3 §5.4).</summary>
public enum LifecycleStatus
{
    Stable = 0,
    Draft = 1,
    Deprecated = 2,
    Unknown = 3,
}

/// <summary>Freshness state derived from <c>stale_after</c> (OKF v0.3 §5.5).</summary>
public enum FreshnessState
{
    Unknown = 0,
    Fresh = 1,
    Stale = 2,
}

/// <summary>Result of resolving a link target or path field inside a bundle (OKF v0.3 §6).</summary>
public enum PathResolutionKind
{
    External = 0,
    Found = 1,
    FallbackRoot = 2,
    Missing = 3,
}

/// <summary>Resolved target of an in-bundle path field or Markdown link.</summary>
public readonly record struct PathResolutionResult(
    PathResolutionKind Kind,
    string? FullPath);
