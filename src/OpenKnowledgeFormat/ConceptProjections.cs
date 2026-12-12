namespace OpenKnowledgeFormat;

/// <summary>Heading section extracted from a concept's Markdig AST.</summary>
public sealed record HeadingSection(
    string Id,
    string Title,
    int Level,
    int StartLine1Based,
    int EndLine1Based,
    string Preview);

/// <summary>AST-derived outline of a concept document (ADR 028 §2.2).</summary>
public sealed record ConceptOutline(
    ConceptId? Id,
    string? Type,
    string? Title,
    IReadOnlyList<HeadingSection> Sections);

/// <summary>Short summary projection extracted from <c>Frontmatter.Description</c> or first AST paragraph.</summary>
public sealed record ConceptPreview(
    ConceptId? Id,
    string? Type,
    string Title,
    string Summary,
    bool FromDescription);

/// <summary>Link target kind inside a concept document.</summary>
public enum ConceptLinkOrigin
{
    MarkdownLink = 0,
    AutoLink = 1,
    PathField = 2,
}

/// <summary>Outgoing link or path-field reference found in a concept document (§6).</summary>
public sealed record ConceptLinkTarget(
    string Target,
    ConceptLinkOrigin Origin,
    string? FieldName,
    int? Line1Based);

/// <summary>AST + frontmatter link and footnote citation projection (§5.1, §6.4, ADR 028 §2.2).</summary>
public sealed record ConceptLinks(
    ConceptId? Id,
    IReadOnlyList<ConceptLinkTarget> Targets,
    IReadOnlyList<string> FootnoteCitations);

/// <summary>Extracted computation contract for an <c>Attested Computation</c> concept (OKF v0.3 §10).</summary>
public sealed record ComputationInfo(
    string? Runtime,
    string? ComputationPath,
    string? InlineCode,
    string? InlineLanguage,
    IReadOnlyList<ParameterDefinition> Parameters,
    ExecutorSpec? Executor,
    AttesterSpec? Attester)
{
    /// <summary>
    /// OKF v0.3 §10.2–§10.3: a concept is attestable only when it has <c>runtime</c>,
    /// <c>attester</c> (with <c>resource</c>), and either a <c>computation</c> path or an inline fenced block.
    /// </summary>
    public bool IsAttestable =>
        !string.IsNullOrWhiteSpace(Runtime)
        && !string.IsNullOrWhiteSpace(Attester?.Resource)
        && (!string.IsNullOrWhiteSpace(ComputationPath) || InlineCode is not null);
}
