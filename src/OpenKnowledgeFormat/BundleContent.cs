using System.Text;

namespace OpenKnowledgeFormat;

/// <summary>
/// In-memory snapshot of one Markdown file inside an OKF v0.3 bundle (pure data, zero IO).
/// </summary>
public sealed record BundleFile(
    string RelativePath,
    string Content);

/// <summary>
/// In-memory snapshot of an OKF v0.3 bundle used by pure validation and scanning passes.
/// </summary>
public sealed record BundleContent
{
    public BundleContent(
        string bundleRoot,
        IReadOnlyList<BundleFile> files,
        IReadOnlySet<string>? knownFilePaths = null,
        IReadOnlySet<string>? knownDirectoryPaths = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleRoot);
        BundleRoot = bundleRoot;
        Files = files ?? throw new ArgumentNullException(nameof(files));

        var normalizedFiles = files
            .Select(f => NormalizeRelative(f.RelativePath))
            .ToArray();

        KnownFilePaths = knownFilePaths ?? new HashSet<string>(normalizedFiles, StringComparer.OrdinalIgnoreCase);

        if (knownDirectoryPaths is not null)
        {
            KnownDirectoryPaths = knownDirectoryPaths;
        }
        else
        {
            var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rel in KnownFilePaths)
            {
                var parts = rel.Split('/', StringSplitOptions.RemoveEmptyEntries);
                for (var len = 1; len < parts.Length; len++)
                {
                    dirs.Add(string.Join('/', parts.Take(len)));
                }
            }

            KnownDirectoryPaths = dirs;
        }
    }

    public string BundleRoot { get; }

    public IReadOnlyList<BundleFile> Files { get; }

    public IReadOnlySet<string> KnownFilePaths { get; }

    public IReadOnlySet<string> KnownDirectoryPaths { get; }

    internal static string NormalizeRelative(string relativePath) =>
        relativePath.Replace('\\', '/').TrimStart('/');

    /// <summary>Reads an OKF bundle snapshot from disk while respecting §3.2 dot-path and symlink boundaries.</summary>
    public static BundleContent LoadFromDirectory(string bundleRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bundleRoot);
        var fullRoot = Path.GetFullPath(bundleRoot);
        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException($"OKF bundle root not found: '{fullRoot}'.");
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var allFiles = new HashSet<string>(comparison);
        var allDirs = new HashSet<string>(comparison);
        var markdownFiles = new List<BundleFile>();

        foreach (var dirPath in Directory.EnumerateDirectories(fullRoot, "*", SearchOption.AllDirectories))
        {
            var relDir = NormalizeRelative(Path.GetRelativePath(fullRoot, dirPath));
            if (HasDotSegment(relDir) || IsSymlinkEscapingBundle(fullRoot, dirPath))
            {
                continue;
            }

            allDirs.Add(relDir);
        }

        foreach (var filePath in Directory.EnumerateFiles(fullRoot, "*", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            var rel = NormalizeRelative(Path.GetRelativePath(fullRoot, filePath));
            if (HasDotSegment(rel) || IsSymlinkEscapingBundle(fullRoot, filePath))
            {
                continue;
            }

            allFiles.Add(rel);
            if (filePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            {
                var content = StripBom(File.ReadAllText(filePath, Encoding.UTF8));
                markdownFiles.Add(new BundleFile(rel, content));
            }
        }

        return new BundleContent(fullRoot, markdownFiles, allFiles, allDirs);
    }

    private static bool HasDotSegment(string relativePosixPath) =>
        relativePosixPath
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(segment => segment.StartsWith('.'));

    private static bool IsSymlinkEscapingBundle(string fullRoot, string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget is not null)
            {
                var resolved = info.ResolveLinkTarget(returnFinalTarget: true);
                if (resolved is not null && !BundlePathResolver.IsInsideBundle(fullRoot, resolved.FullName))
                {
                    return true;
                }
            }

            var dir = Directory.Exists(path) ? new DirectoryInfo(path) : info.Directory;
            while (dir is not null && BundlePathResolver.IsInsideBundle(fullRoot, dir.FullName))
            {
                if (dir.LinkTarget is not null)
                {
                    var resolvedDir = dir.ResolveLinkTarget(returnFinalTarget: true);
                    if (resolvedDir is not null && !BundlePathResolver.IsInsideBundle(fullRoot, resolvedDir.FullName))
                    {
                        return true;
                    }
                }

                if (string.Equals(
                        dir.FullName.TrimEnd(Path.DirectorySeparatorChar),
                        fullRoot.TrimEnd(Path.DirectorySeparatorChar),
                        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    break;
                }

                dir = dir.Parent;
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    private static string StripBom(string text) =>
        text.StartsWith('\uFEFF') ? text[1..] : text;
}
