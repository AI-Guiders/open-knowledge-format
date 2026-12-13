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
        var mdEntries = new List<(string RelativePath, string FullPath)>();
        var visitedDirs = new HashSet<string>(comparison);

        var rootDir = new DirectoryInfo(fullRoot);
        if (IsReparsePointEscapingBundle(fullRoot, rootDir, out var resolvedRoot))
        {
            return new BundleContent(fullRoot, [], allFiles, allDirs);
        }

        visitedDirs.Add(resolvedRoot ?? rootDir.FullName);

        var stack = new Stack<DirectoryInfo>();
        stack.Push(rootDir);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            IEnumerable<FileSystemInfo> entries;
            try
            {
                entries = current.EnumerateFileSystemInfos("*", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                continue;
            }

            foreach (var entry in entries)
            {
                if (entry.Name.StartsWith('.'))
                {
                    continue;
                }

                if (entry is DirectoryInfo subDir)
                {
                    if (IsReparsePointEscapingBundle(fullRoot, subDir, out var resolvedSub))
                    {
                        continue;
                    }

                    if (!visitedDirs.Add(resolvedSub ?? subDir.FullName))
                    {
                        continue;
                    }

                    var relDir = NormalizeRelative(Path.GetRelativePath(fullRoot, subDir.FullName));
                    allDirs.Add(relDir);
                    stack.Push(subDir);
                }
                else if (entry is FileInfo file)
                {
                    if (IsReparsePointEscapingBundle(fullRoot, file, out _))
                    {
                        continue;
                    }

                    var rel = NormalizeRelative(Path.GetRelativePath(fullRoot, file.FullName));
                    allFiles.Add(rel);
                    if (file.Name.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
                    {
                        mdEntries.Add((rel, file.FullName));
                    }
                }
            }
        }

        mdEntries.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.Ordinal));
        var markdownFiles = new BundleFile[mdEntries.Count];
        if (mdEntries.Count > 16)
        {
            Parallel.For(0, mdEntries.Count, i =>
            {
                var (rel, fullPath) = mdEntries[i];
                var content = StripBom(File.ReadAllText(fullPath, Encoding.UTF8));
                markdownFiles[i] = new BundleFile(rel, content);
            });
        }
        else
        {
            for (var i = 0; i < mdEntries.Count; i++)
            {
                var (rel, fullPath) = mdEntries[i];
                var content = StripBom(File.ReadAllText(fullPath, Encoding.UTF8));
                markdownFiles[i] = new BundleFile(rel, content);
            }
        }

        return new BundleContent(fullRoot, markdownFiles, allFiles, allDirs);
    }

    private static bool IsReparsePointEscapingBundle(string fullRoot, FileSystemInfo info, out string? resolvedFullPath)
    {
        resolvedFullPath = null;
        if ((info.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            return false;
        }

        try
        {
            if (info.LinkTarget is not null)
            {
                var resolved = info.ResolveLinkTarget(returnFinalTarget: true);
                if (resolved is not null)
                {
                    resolvedFullPath = resolved.FullName;
                    if (!BundlePathResolver.IsInsideBundle(fullRoot, resolved.FullName))
                    {
                        return true;
                    }
                }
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
