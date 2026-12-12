using System.Globalization;
using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using OpenKnowledgeFormat.Serialization;

namespace OpenKnowledgeFormat;

/// <summary>One dated section inside <c>log.md</c> (OKF v0.3 §9).</summary>
public sealed record BundleLogSection(
    string HeadingText,
    DateOnly? Date,
    int Line1Based,
    IReadOnlyList<string> Entries);

/// <summary>Parsed <c>log.md</c> representation (OKF v0.3 §9).</summary>
public sealed record BundleLog(
    MarkdownDocument Ast,
    bool HasFrontmatter,
    IReadOnlyList<BundleLogSection> Sections)
{
    public static BundleLog Parse(string text, MarkdownPipeline? pipeline = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = text.StartsWith('\uFEFF') ? text[1..] : text;
        var ast = Markdown.Parse(normalized, pipeline ?? OkfMarkdownPipeline.Default);

        var hasFrontmatter = ast.Count > 0 && ast[0] is YamlFrontMatterBlock;
        var blocks = ast.ToArray();
        var sections = ExtractSections(blocks).ToArray();
        return new BundleLog(ast, hasFrontmatter, sections);
    }

    private static IEnumerable<BundleLogSection> ExtractSections(Block[] blocks)
    {
        for (var i = 0; i < blocks.Length; i++)
        {
            if (blocks[i] is not HeadingBlock { Level: 2 } heading)
            {
                continue;
            }

            var headingText = ConceptDocument.ExtractInlinePlainText(heading.Inline);
            var date = DateOnly.TryParseExact(headingText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                ? parsed
                : (DateOnly?)null;

            var entries = blocks
                .Skip(i + 1)
                .TakeWhile(b => b is not HeadingBlock { Level: 2 })
                .OfType<ListBlock>()
                .SelectMany(list => list.OfType<ListItemBlock>())
                .Select(item => string.Join(
                    " ",
                    item.OfType<ParagraphBlock>()
                        .Select(p => ConceptDocument.ExtractInlinePlainText(p.Inline))
                        .Where(s => s.Length > 0)))
                .Where(text => text.Length > 0)
                .ToArray();

            yield return new BundleLogSection(headingText, date, heading.Line + 1, entries);
        }
    }
}
