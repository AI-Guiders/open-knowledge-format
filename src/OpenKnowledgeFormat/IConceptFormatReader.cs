namespace OpenKnowledgeFormat;

/// <summary>
/// Reads and writes OKF v0.3 <see cref="ConceptDocument"/> instances using the unified Markdig AST and SharpYaml.
/// </summary>
public interface IConceptFormatReader
{
    ConceptDocument Read(string text, ConceptId? id = null);

    bool TryReadFrontmatter(string? text, out Frontmatter? frontmatter);

    string Write(ConceptDocument document);
}
