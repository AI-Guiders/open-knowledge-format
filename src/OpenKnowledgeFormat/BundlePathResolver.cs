using System.Text.RegularExpressions;

namespace OpenKnowledgeFormat;

/// <summary>
/// Resolves links (§6.1) and path fields (§6.2) according to OKF v0.3 §6 rules:
/// absolute URIs are external; leading <c>/</c> resolves from bundle root; relative values resolve
/// from the source file's directory; paths escaping the bundle root are external and never read locally.
/// </summary>
public static partial class BundlePathResolver
{
    private static readonly Regex SchemeRegex = CreateSchemeRegex();

    /// <summary>
    /// Pure in-memory POSIX path resolution against <see cref="BundleContent"/> (zero filesystem IO).
    /// </summary>
    public static PathResolutionResult ResolveInBundle(
        BundleContent bundle,
        string sourceRelativePath,
        string target,
        bool isPathField,
        bool allowRootFallback)
    {
        ArgumentNullException.ThrowIfNull(bundle);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRelativePath);
        ArgumentNullException.ThrowIfNull(target);

        var trimmed = target.Trim();
        if (SchemeRegex.IsMatch(trimmed) || trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return new PathResolutionResult(PathResolutionKind.External, null);
        }

        var withoutFragment = trimmed.Split('#', 2)[0].Split('?', 2)[0];
        var clean = Uri.UnescapeDataString(withoutFragment).Replace('\\', '/');
        var normalizedSource = BundleContent.NormalizeRelative(sourceRelativePath);
        if (clean.Length == 0)
        {
            return new PathResolutionResult(PathResolutionKind.Found, normalizedSource);
        }

        var fromRoot = clean.StartsWith('/');
        var baseSegments = fromRoot
            ? []
            : GetDirectorySegments(normalizedSource);

        if (!TryNormalizeSegments(baseSegments, clean.TrimStart('/'), out var candidate))
        {
            return new PathResolutionResult(PathResolutionKind.External, null);
        }

        if (ContainsInBundle(bundle, candidate))
        {
            return new PathResolutionResult(PathResolutionKind.Found, candidate);
        }

        if (isPathField && allowRootFallback && !fromRoot
            && TryNormalizeSegments([], clean.TrimStart('/'), out var fallbackCandidate)
            && ContainsInBundle(bundle, fallbackCandidate))
        {
            return new PathResolutionResult(PathResolutionKind.FallbackRoot, fallbackCandidate);
        }

        return new PathResolutionResult(PathResolutionKind.Missing, null);
    }

    public static ConceptId? TryResolveConceptIdInBundle(
        BundleContent bundle,
        string sourceRelativePath,
        string target,
        bool isPathField,
        bool allowRootFallback)
    {
        var res = ResolveInBundle(bundle, sourceRelativePath, target, isPathField, allowRootFallback);
        if (res.Kind is not (PathResolutionKind.Found or PathResolutionKind.FallbackRoot) || res.FullPath is null)
        {
            return null;
        }

        var rel = res.FullPath;
        if (!rel.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || !bundle.KnownFilePaths.Contains(rel))
        {
            return null;
        }

        var fileName = rel.Split('/')[^1];
        if (string.Equals(fileName, "index.md", StringComparison.Ordinal)
            || string.Equals(fileName, "log.md", StringComparison.Ordinal))
        {
            return null;
        }

        return ConceptId.FromRelativePath(rel);
    }

    public static PathResolutionResult Resolve(
        string bundleRoot,
        string sourceFilePath,
        string target,
        bool isPathField,
        bool allowRootFallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        ArgumentNullException.ThrowIfNull(target);

        var trimmed = target.Trim();
        if (SchemeRegex.IsMatch(trimmed) || trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return new PathResolutionResult(PathResolutionKind.External, null);
        }

        var withoutFragment = trimmed.Split('#', 2)[0].Split('?', 2)[0];
        var clean = Uri.UnescapeDataString(withoutFragment);
        if (clean.Length == 0)
        {
            return new PathResolutionResult(PathResolutionKind.Found, Path.GetFullPath(sourceFilePath));
        }

        var fullBundleRoot = Path.GetFullPath(bundleRoot);
        var fromRoot = clean.StartsWith('/');
        var baseDir = fromRoot
            ? fullBundleRoot
            : Path.GetDirectoryName(Path.GetFullPath(sourceFilePath)) ?? fullBundleRoot;

        var relativePart = clean.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var candidate = Path.GetFullPath(Path.Combine(baseDir, relativePart));

        if (!IsInsideBundle(fullBundleRoot, candidate))
        {
            return new PathResolutionResult(PathResolutionKind.External, null);
        }

        if (File.Exists(candidate) || Directory.Exists(candidate))
        {
            return new PathResolutionResult(PathResolutionKind.Found, candidate);
        }

        if (isPathField && allowRootFallback && !fromRoot)
        {
            var fallbackCandidate = Path.GetFullPath(Path.Combine(fullBundleRoot, relativePart));
            if (IsInsideBundle(fullBundleRoot, fallbackCandidate)
                && (File.Exists(fallbackCandidate) || Directory.Exists(fallbackCandidate)))
            {
                return new PathResolutionResult(PathResolutionKind.FallbackRoot, fallbackCandidate);
            }
        }

        return new PathResolutionResult(PathResolutionKind.Missing, null);
    }

    public static bool IsInsideBundle(string bundleRoot, string fullPath)
    {
        var root = Path.GetFullPath(bundleRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var target = Path.GetFullPath(fullPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (string.Equals(root, target, comparison))
        {
            return true;
        }

        return target.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }

    public static ConceptId? TryResolveConceptId(
        string bundleRoot,
        string sourceFilePath,
        string target,
        bool isPathField,
        bool allowRootFallback)
    {
        var res = Resolve(bundleRoot, sourceFilePath, target, isPathField, allowRootFallback);
        if (res.Kind is not (PathResolutionKind.Found or PathResolutionKind.FallbackRoot) || res.FullPath is null)
        {
            return null;
        }

        if (!res.FullPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || !File.Exists(res.FullPath))
        {
            return null;
        }

        var fileName = Path.GetFileName(res.FullPath);
        if (string.Equals(fileName, "index.md", StringComparison.Ordinal)
            || string.Equals(fileName, "log.md", StringComparison.Ordinal))
        {
            return null;
        }

        return ConceptId.FromFilePath(bundleRoot, res.FullPath);
    }

    private static bool ContainsInBundle(BundleContent bundle, string normalizedRelative) =>
        normalizedRelative.Length == 0
        || bundle.KnownFilePaths.Contains(normalizedRelative)
        || bundle.KnownDirectoryPaths.Contains(normalizedRelative);

    private static string[] GetDirectorySegments(string normalizedRelativeFile)
    {
        var parts = normalizedRelativeFile.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 1 ? [] : parts[..^1];
    }

    private static bool TryNormalizeSegments(string[] baseSegments, string relativeTarget, out string normalized)
    {
        var stack = new List<string>(baseSegments);
        foreach (var raw in relativeTarget.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw == ".")
            {
                continue;
            }

            if (raw == "..")
            {
                if (stack.Count == 0)
                {
                    normalized = string.Empty;
                    return false;
                }

                stack.RemoveAt(stack.Count - 1);
                continue;
            }

            stack.Add(raw);
        }

        normalized = string.Join('/', stack);
        return true;
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.-]*:", RegexOptions.CultureInvariant)]
    private static partial Regex CreateSchemeRegex();
}
