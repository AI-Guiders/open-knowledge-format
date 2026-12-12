using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Renderers.Roundtrip;
using Markdig.Renderers.Roundtrip.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace OpenKnowledgeFormat.Serialization;

/// <summary>
/// Immutable <see cref="MarkdownPipeline"/> configuration for OKF v0.3 (§4, §4.2, ADR 028):
/// <c>EnableTrackTrivia()</c>, <c>UseYamlFrontMatter()</c>, <c>UsePipeTables()</c>,
/// <c>UseFootnotes()</c>, <c>UseAutoLinks()</c>, <c>UseTaskLists()</c>.
/// </summary>
public static class OkfMarkdownPipeline
{
    public static MarkdownPipeline CreateDefault() =>
        MarkdownFlavor.Default.BuildPipeline();

    public static MarkdownPipeline Default { get; } = CreateDefault();

    public static string RenderRoundtrip(MarkdownDocument document, MarkdownPipeline? pipeline = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var activePipeline = pipeline ?? Default;
        var useCrlf = HasCrLfNewLine(document);
        using var writer = new StringWriter { NewLine = useCrlf ? "\r\n" : "\n" };
        var renderer = new RoundtripRenderer(writer);
        activePipeline.Setup(renderer);
        InstallOkfRoundtripRenderers(renderer);
        renderer.Render(document);
        return writer.ToString();
    }

    private static bool HasCrLfNewLine(MarkdownDocument document)
    {
        foreach (var block in document)
        {
            if (block.NewLine == Markdig.Helpers.NewLine.CarriageReturnLineFeed)
            {
                return true;
            }

            if (block is Markdig.Extensions.Yaml.YamlFrontMatterBlock fm
                && fm.Lines.Count > 0
                && fm.Lines.Lines[0].NewLine == Markdig.Helpers.NewLine.CarriageReturnLineFeed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Markdig's <c>PipeTableParser</c> with <c>EnableTrackTrivia()</c> leaves an empty <see cref="ParagraphBlock"/>
    /// (carrying the table's <c>LinesBefore</c>/<c>LinesAfter</c>) immediately preceding the <see cref="Table"/>.
    /// Transfer that trivia onto the <see cref="Table"/> and remove the ghost paragraph so AST and roundtrip are clean.
    /// </summary>
    internal static void NormalizePipeTableTrivia(MarkdownDocument document) =>
        NormalizeContainer(document);

    private static void NormalizeContainer(ContainerBlock container)
    {
        for (var i = 0; i < container.Count; i++)
        {
            if (container[i] is ContainerBlock childContainer)
            {
                NormalizeContainer(childContainer);
            }

            if (i + 1 < container.Count
                && container[i] is ParagraphBlock ghost
                && container[i + 1] is Table table
                && ghost.Line == table.Line
                && IsEmptyOrLineBreakOnly(ghost))
            {
                if (ghost.LinesBefore is { Count: > 0 })
                {
                    table.LinesBefore ??= [];
                    table.LinesBefore.InsertRange(0, ghost.LinesBefore);
                }

                if (ghost.LinesAfter is { Count: > 0 })
                {
                    table.LinesAfter ??= [];
                    table.LinesAfter.AddRange(ghost.LinesAfter);
                }

                container.RemoveAt(i);
                i--;
            }
        }
    }

    private static bool IsEmptyOrLineBreakOnly(ParagraphBlock para)
    {
        if (para.Inline is null)
        {
            return true;
        }

        foreach (var inline in para.Inline)
        {
            if (inline is not LineBreakInline)
            {
                return false;
            }
        }

        return true;
    }

    internal static void InstallOkfRoundtripRenderers(RoundtripRenderer renderer)
    {
        // Insert before base LinkReferenceDefinitionRenderer so FootnoteLinkReferenceDefinition wins.
        var linkRefDefRenderer = renderer.ObjectRenderers.Find<LinkReferenceDefinitionRenderer>();
        if (linkRefDefRenderer is not null)
        {
            var idx = renderer.ObjectRenderers.IndexOf(linkRefDefRenderer);
            renderer.ObjectRenderers.Insert(idx, new FootnoteLinkReferenceDefinitionRoundtripRenderer());
        }
        else
        {
            renderer.ObjectRenderers.AddIfNotAlready<FootnoteLinkReferenceDefinitionRoundtripRenderer>();
        }

        // Replace LinkInlineRenderer to preserve bare AutoLinks (https://...) without turning them into [url](url).
        var baseLinkRenderer = renderer.ObjectRenderers.Find<LinkInlineRenderer>();
        if (baseLinkRenderer is not null)
        {
            var idx = renderer.ObjectRenderers.IndexOf(baseLinkRenderer);
            renderer.ObjectRenderers[idx] = new OkfLinkInlineRoundtripRenderer();
        }

        renderer.ObjectRenderers.AddIfNotAlready<PipeTableRoundtripRenderer>();
        renderer.ObjectRenderers.AddIfNotAlready<TaskListRoundtripRenderer>();
        renderer.ObjectRenderers.AddIfNotAlready<FootnoteLinkRoundtripRenderer>();
        renderer.ObjectRenderers.AddIfNotAlready<FootnoteGroupRoundtripRenderer>();
    }
}
