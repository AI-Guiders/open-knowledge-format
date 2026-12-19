using System.Text;
using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat.Serialization;

namespace OpenKnowledgeFormat;

/// <summary>
/// Immutable bundle-level metadata from the bundle-root <c>index.md</c> frontmatter (OKF v0.3 §8.1).
/// </summary>
public sealed record BundleMetadata
{
    public string? OkfVersion { get; init; }

    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? License { get; init; }

    public IReadOnlyDictionary<string, object?>? Extensions { get; init; }
}

/// <summary>Entry inside an <c>index.md</c> directory listing (OKF v0.3 §8).</summary>
public sealed record BundleIndexEntry(
    string Title,
    string Target,
    string? Description);

/// <summary>Heading group inside an <c>index.md</c> file (OKF v0.3 §8).</summary>
public sealed record BundleIndexSection(
    string Heading,
    IReadOnlyList<BundleIndexEntry> Entries);

/// <summary>
/// Parsed <c>index.md</c> representation (OKF v0.3 §8).
/// Only the bundle-root <c>index.md</c> may carry <see cref="Metadata"/>.
/// </summary>
public sealed record BundleIndex(
    MarkdownDocument Ast,
    BundleMetadata? Metadata,
    IReadOnlyList<BundleIndexSection> Sections)
{
    public static BundleIndex Parse(string text, bool isBundleRoot = true, MarkdownPipeline? pipeline = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = text.StartsWith('\uFEFF') ? text[1..] : text;
        var ast = Markdown.Parse(normalized, pipeline ?? OkfMarkdownPipeline.Default);

        BundleMetadata? metadata = null;
        if (isBundleRoot && ast.Count > 0 && ast[0] is YamlFrontMatterBlock fmBlock)
        {
            metadata = FrontmatterYamlSerializer.DeserializeBundleMetadata(fmBlock.Lines.ToString());
        }

        var sections = PartitionSections(ast).ToArray();
        return new BundleIndex(ast, metadata, sections);
    }

    private static IEnumerable<BundleIndexSection> PartitionSections(MarkdownDocument ast)
    {
        var blocks = ast.Where(b => b is not YamlFrontMatterBlock).ToArray();
        if (blocks.Length == 0)
        {
            yield break;
        }

        var i = 0;
        while (i < blocks.Length)
        {
            var heading = string.Empty;
            if (blocks[i] is HeadingBlock hb)
            {
                heading = ConceptDocument.ExtractInlinePlainText(hb.Inline);
                i++;
            }

            var entries = blocks
                .Skip(i)
                .TakeWhile(b => b is not HeadingBlock)
                .OfType<ListBlock>()
                .SelectMany(list => list.OfType<ListItemBlock>())
                .SelectMany(item => item.OfType<ParagraphBlock>())
                .Where(para => para.Inline is not null)
                .Select(para => ParseIndexEntry(para.Inline!))
                .Where(entry => entry is not null)
                .Cast<BundleIndexEntry>()
                .ToArray();

            i += blocks.Skip(i).TakeWhile(b => b is not HeadingBlock).Count();

            if (heading.Length > 0 || entries.Length > 0)
            {
                yield return new BundleIndexSection(heading, entries);
            }
        }
    }

    /// <summary>
    /// Renders an <c>index.md</c> body while preserving an existing bundle-root frontmatter block verbatim (§8.1).
    /// </summary>
    public static string Render(
        IEnumerable<BundleIndexSection> sections,
        bool isBundleRoot,
        string? existingRootIndexText = null,
        BundleMetadata? defaultMetadata = null)
    {
        ArgumentNullException.ThrowIfNull(sections);
        var sb = new StringBuilder();

        if (isBundleRoot)
        {
            var preservedFrontmatter = ExtractExistingFrontmatterBlock(existingRootIndexText);
            if (preservedFrontmatter is not null)
            {
                sb.Append(preservedFrontmatter).Append("\n\n");
            }
            else if (defaultMetadata is not null)
            {
                var yaml = FrontmatterYamlSerializer.SerializeBundleMetadata(defaultMetadata);
                sb.Append("---\n").Append(yaml).Append("\n---\n\n");
            }
            else
            {
                sb.Append("---\nokf_version: \"0.3\"\n---\n\n");
            }
        }

        var first = true;
        foreach (var section in sections)
        {
            if (!first)
            {
                sb.Append('\n');
            }

            first = false;
            if (!string.IsNullOrWhiteSpace(section.Heading))
            {
                sb.Append("# ").Append(section.Heading.Trim()).Append("\n\n");
            }

            foreach (var entry in section.Entries)
            {
                sb.Append("* [").Append(entry.Title).Append("](").Append(entry.Target).Append(')');
                if (!string.IsNullOrWhiteSpace(entry.Description))
                {
                    sb.Append(" - ").Append(entry.Description.Trim());
                }

                sb.Append('\n');
            }
        }

        return sb.ToString();
    }

    private static string? ExtractExistingFrontmatterBlock(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var normalized = text.StartsWith('\uFEFF') ? text[1..] : text;
        var ast = Markdown.Parse(normalized, OkfMarkdownPipeline.Default);
        if (ast.Count > 0 && ast[0] is YamlFrontMatterBlock fmBlock)
        {
            return $"---\n{fmBlock.Lines.ToString().TrimEnd('\r', '\n')}\n---";
        }

        return null;
    }

    private static BundleIndexEntry? ParseIndexEntry(ContainerInline inline)
    {
        var link = inline.Descendants().OfType<LinkInline>().FirstOrDefault(l => !l.IsImage && !string.IsNullOrWhiteSpace(l.Url));
        if (link is null)
        {
            return null;
        }

        var title = ConceptDocument.ExtractInlinePlainText(link);
        var fullText = ConceptDocument.ExtractInlinePlainText(inline);
        string? description = null;

        var dashIdx = fullText.IndexOf(" - ", StringComparison.Ordinal);
        if (dashIdx >= 0 && dashIdx + 3 < fullText.Length)
        {
            description = fullText[(dashIdx + 3)..].Trim();
        }

        return new BundleIndexEntry(title, link.Url!, description);
    }

    /// <summary>
    /// Builds ordered <see cref="BundleIndexSection"/> groups from scanned concepts.
    /// Defaults to grouping by top-level directory (or "General" for root files).
    /// </summary>
    public static IReadOnlyList<BundleIndexSection> BuildSections(
        IEnumerable<ScannedConcept> concepts,
        Func<ScannedConcept, string>? groupBy = null,
        bool includeDescriptions = true)
    {
        ArgumentNullException.ThrowIfNull(concepts);
        var selector = groupBy ?? DefaultGroupSelector;

        return concepts
            .GroupBy(selector, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new BundleIndexSection(
                g.Key,
                g.OrderBy(c => c.RelativePath, StringComparer.Ordinal)
                    .Select(c => new BundleIndexEntry(
                        c.Title,
                        c.RelativePath,
                        includeDescriptions ? c.Description : null))
                    .ToArray()))
            .ToArray();
    }

    private static string DefaultGroupSelector(ScannedConcept concept)
    {
        var normalized = BundleContent.NormalizeRelative(concept.RelativePath);
        var slash = normalized.IndexOf('/');
        return slash > 0 ? normalized[..slash] : "General";
    }
}
