namespace OpenKnowledgeFormat;

/// <summary>Summary of a scanned concept in an OKF v0.3 bundle.</summary>
public sealed record ScannedConcept(
    ConceptId Id,
    string RelativePath,
    string Type,
    string Title,
    string? Description,
    IReadOnlyList<string> Tags,
    string? Resource,
    LifecycleStatus Status,
    bool IsCurrent,
    string? SupersededBy,
    ConceptId? ReplacementId,
    TrustTier TrustTier,
    bool VerifiedBeforeChange,
    string? GeneratedAt,
    string? StaleAfter,
    FreshnessState Freshness,
    string? Runtime);

/// <summary>Result of scanning an OKF v0.3 bundle (analogous to upstream <c>scan.py</c>).</summary>
public sealed record BundleScanResult(
    string BundleRoot,
    BundleMetadata? Metadata,
    IReadOnlyList<ScannedConcept> Concepts,
    IReadOnlyList<string> SkippedFiles);

public interface IBundleScanner
{
    BundleScanResult Scan(string bundleRoot, DateTimeOffset? now = null);

    BundleScanResult Scan(BundleContent bundle, DateTimeOffset? now = null);
}

/// <summary>Scans a bundle directory or in-memory <see cref="BundleContent"/> for OKF v0.3 concepts and evaluates trust/lifecycle/freshness.</summary>
public sealed class BundleScanner : IBundleScanner
{
    private readonly IConceptFormatReader _reader;

    public static BundleScanner Default { get; } = new(ConceptFormatReader.Default);

    public BundleScanner(IConceptFormatReader reader)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
    }

    public BundleScanResult Scan(string bundleRoot, DateTimeOffset? now = null)
    {
        var bundle = BundleContent.LoadFromDirectory(bundleRoot);
        return Scan(bundle, now);
    }

    public BundleScanResult Scan(BundleContent bundle, DateTimeOffset? now = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);

        var clock = now ?? DateTimeOffset.UtcNow;
        var rootIndex = bundle.Files.FirstOrDefault(f =>
            string.Equals(BundleContent.NormalizeRelative(f.RelativePath), "index.md", StringComparison.Ordinal));

        BundleMetadata? metadata = null;
        if (rootIndex is not null)
        {
            try
            {
                metadata = BundleIndex.Parse(rootIndex.Content, isBundleRoot: true).Metadata;
            }
            catch
            {
                // Keep scanning concepts even if root index.md is malformed.
            }
        }

        var allowRootFallback = ShouldAllowRootFallback(metadata?.OkfVersion);
        var entries = bundle.Files
            .Select(file => (file, relPath: BundleContent.NormalizeRelative(file.RelativePath)))
            .Where(x => !IsReservedFile(x.relPath))
            .OrderBy(x => x.relPath, StringComparer.Ordinal)
            .Select(x => ScanFile(bundle, x.relPath, x.file.Content, clock, allowRootFallback))
            .ToArray();

        var concepts = entries
            .Where(e => e.Concept is not null)
            .Select(e => e.Concept!)
            .ToArray();

        var skipped = entries
            .Where(e => e.Concept is null)
            .Select(e => e.RelativePath)
            .ToArray();

        return new BundleScanResult(bundle.BundleRoot, metadata, concepts, skipped);
    }

    private (string RelativePath, ScannedConcept? Concept) ScanFile(
        BundleContent bundle,
        string relPath,
        string content,
        DateTimeOffset clock,
        bool allowRootFallback)
    {
        ConceptDocument doc;
        try
        {
            var id = ConceptId.FromRelativePath(relPath);
            doc = _reader.Read(content, id);
        }
        catch
        {
            return (relPath, null);
        }

        if (!doc.IsConcept || doc.Frontmatter is null)
        {
            return (relPath, null);
        }

        var fm = doc.Frontmatter;
        var status = doc.GetLifecycleStatus();
        var replacement = status == LifecycleStatus.Deprecated && !string.IsNullOrWhiteSpace(fm.SupersededBy)
            ? BundlePathResolver.TryResolveConceptIdInBundle(bundle, relPath, fm.SupersededBy, isPathField: true, allowRootFallback)
            : null;

        var currentVerifications = doc.GetCurrentVerifications();
        var verifiedBeforeChange = fm.Verified is { Count: > 0 } && currentVerifications.Count == 0;
        var fileName = relPath.Split('/')[^1];
        var title = !string.IsNullOrWhiteSpace(fm.Title)
            ? fm.Title.Trim()
            : Path.GetFileNameWithoutExtension(fileName).Replace('-', ' ').Replace('_', ' ').Trim();

        return (
            relPath,
            new ScannedConcept(
                Id: doc.Id!.Value,
                RelativePath: relPath,
                Type: fm.Type!,
                Title: title,
                Description: fm.Description,
                Tags: fm.Tags ?? [],
                Resource: fm.Resource,
                Status: status,
                IsCurrent: doc.IsCurrent,
                SupersededBy: fm.SupersededBy,
                ReplacementId: replacement,
                TrustTier: doc.GetTrustTier(),
                VerifiedBeforeChange: verifiedBeforeChange,
                GeneratedAt: fm.Generated?.At ?? fm.Timestamp,
                StaleAfter: fm.StaleAfter,
                Freshness: doc.GetFreshness(clock),
                Runtime: fm.Runtime));
    }

    private static bool IsReservedFile(string relPath)
    {
        var fileName = relPath.Split('/')[^1];
        return string.Equals(fileName, "index.md", StringComparison.Ordinal)
            || string.Equals(fileName, "log.md", StringComparison.Ordinal);
    }

    private static bool ShouldAllowRootFallback(string? okfVersion)
    {
        if (string.IsNullOrWhiteSpace(okfVersion))
        {
            return true;
        }

        var parts = okfVersion.Split('.');
        if (parts.Length >= 2 && int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor))
        {
            return major == 0 && minor <= 2;
        }

        return true;
    }
}
