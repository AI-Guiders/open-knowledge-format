using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Renderers.Roundtrip;
using Markdig.Renderers.Roundtrip.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace OpenKnowledgeFormat.Serialization;

internal sealed class PipeTableRoundtripRenderer : RoundtripObjectRenderer<Table>
{
    protected override void Write(RoundtripRenderer renderer, Table table)
    {
        renderer.RenderLinesBefore(table);

        var colCount = table.ColumnDefinitions.Count;
        foreach (var block in table)
        {
            if (block is not TableRow row)
            {
                continue;
            }

            renderer.Write('|');
            for (var c = 0; c < row.Count; c++)
            {
                renderer.Write(' ');
                if (row[c] is TableCell cell)
                {
                    foreach (var cellBlock in cell)
                    {
                        if (cellBlock is ParagraphBlock para)
                        {
                            renderer.WriteLeafInline(para);
                        }
                        else
                        {
                            renderer.Write(cellBlock);
                        }
                    }
                }

                renderer.Write(" |");
            }

            var cols = Math.Max(colCount, row.Count);
            for (var c = row.Count; c < cols; c++)
            {
                renderer.Write("  |");
            }

            renderer.WriteLine();

            if (row.IsHeader)
            {
                renderer.Write('|');
                for (var c = 0; c < cols; c++)
                {
                    var alignment = c < table.ColumnDefinitions.Count
                        ? table.ColumnDefinitions[c].Alignment
                        : null;
                    var sep = alignment switch
                    {
                        TableColumnAlign.Left => ":---",
                        TableColumnAlign.Right => "---:",
                        TableColumnAlign.Center => ":---:",
                        _ => "---",
                    };
                    renderer.Write(' ').Write(sep).Write(" |");
                }

                renderer.WriteLine();
            }
        }

        renderer.RenderLinesAfter(table);
    }
}

internal sealed class TaskListRoundtripRenderer : RoundtripObjectRenderer<TaskList>
{
    protected override void Write(RoundtripRenderer renderer, TaskList obj)
    {
        renderer.Write(obj.Checked ? "[x]" : "[ ]");
    }
}

internal sealed class FootnoteLinkRoundtripRenderer : RoundtripObjectRenderer<FootnoteLink>
{
    protected override void Write(RoundtripRenderer renderer, FootnoteLink obj)
    {
        if (obj.IsBackLink)
        {
            return;
        }

        var label = obj.Footnote?.Label;
        if (string.IsNullOrEmpty(label))
        {
            label = $"^{obj.Index}";
        }
        else if (!label.StartsWith('^'))
        {
            label = "^" + label;
        }

        renderer.Write('[').Write(label).Write(']');
    }
}

internal sealed class FootnoteLinkReferenceDefinitionRoundtripRenderer
    : RoundtripObjectRenderer<FootnoteLinkReferenceDefinition>
{
    protected override void Write(RoundtripRenderer renderer, FootnoteLinkReferenceDefinition obj)
    {
        renderer.RenderLinesBefore(obj);
        var label = obj.Label ?? obj.Footnote?.Label ?? string.Empty;
        if (!label.StartsWith('^'))
        {
            label = "^" + label;
        }

        renderer.Write('[').Write(label).Write("]:");

        if (obj.Footnote is { Count: > 0 } footnote)
        {
            for (var i = 0; i < footnote.Count; i++)
            {
                if (i == 0 && footnote[i] is ParagraphBlock firstPara)
                {
                    var needsSpace = firstPara.Inline?.FirstChild is not LiteralInline lit
                        || lit.Content.IsEmpty
                        || lit.Content.Text is null
                        || !char.IsWhiteSpace(lit.Content.Text[lit.Content.Start]);
                    if (needsSpace)
                    {
                        renderer.Write(' ');
                    }

                    renderer.WriteLeafInline(firstPara);
                    var lastContentInline = firstPara.Inline?.LastOrDefault(x => x is not FootnoteLink { IsBackLink: true });
                    if (firstPara.NewLine != Markdig.Helpers.NewLine.None
                        && lastContentInline is not LineBreakInline)
                    {
                        renderer.WriteLine();
                    }
                }
                else
                {
                    renderer.Write(footnote[i]);
                }
            }
        }
        else
        {
            renderer.WriteLine();
        }

        renderer.RenderLinesAfter(obj);
    }
}

internal sealed class FootnoteGroupRoundtripRenderer : RoundtripObjectRenderer<FootnoteGroup>
{
    protected override void Write(RoundtripRenderer renderer, FootnoteGroup obj)
    {
        // Footnote definitions are rendered in-place via FootnoteLinkReferenceDefinitionRoundtripRenderer.
    }
}

internal sealed class OkfLinkInlineRoundtripRenderer : RoundtripObjectRenderer<LinkInline>
{
    private readonly LinkInlineRenderer _inner = new();

    protected override void Write(RoundtripRenderer renderer, LinkInline obj)
    {
        if (obj.IsAutoLink && !obj.UrlHasPointyBrackets && !obj.IsImage && !string.IsNullOrEmpty(obj.Url))
        {
            renderer.Write(obj.Url);
            return;
        }

        _inner.Write(renderer, obj);
    }
}
