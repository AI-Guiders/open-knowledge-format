using Markdig;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using OpenKnowledgeFormat.Serialization;
using SharpYaml;

namespace OpenKnowledgeFormat;

/// <summary>
/// Unified OKF v0.3 reader and writer backed by <c>Markdig</c> AST (<see cref="YamlFrontMatterBlock"/> +
/// <c>RoundtripRenderer</c>) and <c>SharpYaml</c> YAML 1.2 Core Schema (ADR 028 §2.2).
/// </summary>
public sealed class ConceptFormatReader : IConceptFormatReader
{
    private readonly MarkdownPipeline _pipeline;
    private readonly YamlSerializerOptions _yamlOptions;

    public static ConceptFormatReader Default { get; } = new();

    public ConceptFormatReader(MarkdownPipeline? pipeline = null, YamlSerializerOptions? yamlOptions = null)
    {
        _pipeline = pipeline ?? OkfMarkdownPipeline.Default;
        _yamlOptions = yamlOptions ?? FrontmatterYamlSerializer.DefaultOptions;
    }

    public ConceptDocument Read(string text, ConceptId? id = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var normalized = StripBom(text);
        var ast = Markdown.Parse(normalized, _pipeline);

        Frontmatter? frontmatter = null;
        if (ast.Count > 0 && ast[0] is YamlFrontMatterBlock fmBlock)
        {
            var yaml = fmBlock.Lines.ToString();
            frontmatter = FrontmatterYamlSerializer.Deserialize(yaml, _yamlOptions);
        }

        return new ConceptDocument(ast, frontmatter, id);
    }

    public bool TryReadFrontmatter(string? text, out Frontmatter? frontmatter)
    {
        frontmatter = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var normalized = StripBom(text);
        var ast = Markdown.Parse(normalized, _pipeline);
        if (ast.Count == 0 || ast[0] is not YamlFrontMatterBlock fmBlock)
        {
            return false;
        }

        return FrontmatterYamlSerializer.TryDeserialize(fmBlock.Lines.ToString(), out frontmatter, _yamlOptions);
    }

    public string Write(ConceptDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        if (document.IsFrontmatterModified)
        {
            SyncFrontmatterBlock(document);
        }

        return OkfMarkdownPipeline.RenderRoundtrip(document.Ast, _pipeline);
    }

    private void SyncFrontmatterBlock(ConceptDocument document)
    {
        var existing = document.FrontmatterBlock;
        if (document.Frontmatter is null)
        {
            if (existing is not null)
            {
                document.Ast.Remove(existing);
            }

            return;
        }

        var yaml = FrontmatterYamlSerializer.Serialize(document.Frontmatter, _yamlOptions);
        if (existing is null)
        {
            var parsed = Markdown.Parse($"---\n{yaml}\n---\n\n# _\n", _pipeline);
            var block = (YamlFrontMatterBlock)parsed[0];
            var spacer = parsed.Count > 1 ? parsed[1].LinesBefore : null;
            parsed.RemoveAt(0);

            if (document.Ast.Count > 0 && document.Ast[0] is Block first && spacer is { Count: > 0 })
            {
                first.LinesBefore ??= [];
                if (first.LinesBefore.Count == 0)
                {
                    first.LinesBefore.AddRange(spacer);
                }
            }

            document.Ast.Insert(0, block);
        }
        else
        {
            ReplaceLines(existing, yaml);
        }
    }

    private void ReplaceLines(YamlFrontMatterBlock block, string yaml)
    {
        var parsed = Markdown.Parse($"---\n{yaml}\n---\n", _pipeline);
        var fresh = (YamlFrontMatterBlock)parsed[0];
        block.Lines = fresh.Lines;
        block.CodeBlockLines.Clear();
        block.CodeBlockLines.AddRange(fresh.CodeBlockLines);
        block.NewLine = fresh.NewLine;
    }

    private static string StripBom(string text) =>
        text.StartsWith('\uFEFF') ? text[1..] : text;
}
