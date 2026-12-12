using System.Text;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace OpenKnowledgeFormat;

/// <summary>
/// Unified OKF v0.3 concept document: a single <see cref="MarkdownDocument"/> AST
/// (including <see cref="YamlFrontMatterBlock"/> when present) paired with immutable <see cref="Frontmatter"/> (ADR 028 §2.1).
/// </summary>
public sealed record ConceptDocument
{
    public ConceptDocument(
        MarkdownDocument ast,
        Frontmatter? frontmatter = null,
        ConceptId? id = null,
        bool isFrontmatterModified = false)
    {
        Ast = ast ?? throw new ArgumentNullException(nameof(ast));
        Frontmatter = frontmatter;
        Id = id;
        IsFrontmatterModified = isFrontmatterModified;
    }

    public ConceptId? Id { get; init; }

    public Frontmatter? Frontmatter { get; init; }

    /// <summary>Single unified Markdig AST representing the entire Markdown document (frontmatter + body).</summary>
    public MarkdownDocument Ast { get; init; }

    /// <summary>
    /// Indicates whether <see cref="Frontmatter"/> was replaced or updated since parsing
    /// and should be re-serialized on write. Leaving untouched frontmatter unmodified preserves verbatim formatting (§4).
    /// </summary>
    public bool IsFrontmatterModified { get; init; }

    /// <summary>Leading <see cref="YamlFrontMatterBlock"/> inside <see cref="Ast"/>, if present.</summary>
    public YamlFrontMatterBlock? FrontmatterBlock => Ast.OfType<YamlFrontMatterBlock>().FirstOrDefault();

    /// <summary>True when frontmatter has a non-empty <c>type</c> (§3.2).</summary>
    public bool IsConcept => !string.IsNullOrWhiteSpace(Frontmatter?.Type);

    /// <summary>Returns a new <see cref="ConceptDocument"/> with updated <see cref="Frontmatter"/>.</summary>
    public ConceptDocument WithFrontmatter(Frontmatter? frontmatter) =>
        this with { Frontmatter = frontmatter, IsFrontmatterModified = true };

    /// <summary>Returns a new <see cref="ConceptDocument"/> with <see cref="Frontmatter"/> cleared.</summary>
    public ConceptDocument WithoutFrontmatter() =>
        this with { Frontmatter = null, IsFrontmatterModified = true };

    /// <summary>Transforms <see cref="Frontmatter"/> purely and marks it for serialization on write.</summary>
    public ConceptDocument TransformFrontmatter(Func<Frontmatter, Frontmatter> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return this with
        {
            Frontmatter = update(Frontmatter ?? new Frontmatter()),
            IsFrontmatterModified = true,
        };
    }

    /// <summary>Reads a typed extension profile from <see cref="Frontmatter"/> (§4.1, ADR 028 §2.3).</summary>
    public TProfile? GetProfile<TProfile>() where TProfile : class =>
        Frontmatter?.GetExtension<TProfile>();

    /// <summary>Returns a new <see cref="ConceptDocument"/> with the typed extension profile merged into <see cref="Frontmatter"/>.</summary>
    public ConceptDocument WithProfile<TProfile>(TProfile profile) where TProfile : class
    {
        ArgumentNullException.ThrowIfNull(profile);
        return TransformFrontmatter(fm => fm.WithExtension(profile));
    }

    /// <summary>Returns current verification events (<c>at &gt;= generated.at</c>, or all valid events when <c>generated.at</c> is absent) per §5.3.</summary>
    public IReadOnlyList<VerifiedEvent> GetCurrentVerifications()
    {
        if (Frontmatter?.Verified is not { Count: > 0 })
        {
            return [];
        }

        var validEvents = Frontmatter.Verified
            .Where(e => !string.IsNullOrWhiteSpace(e.By) && ConceptTimestamp.ParseOrNull(e.At) is not null)
            .ToArray();

        if (validEvents.Length == 0)
        {
            return [];
        }

        var generatedRaw = !string.IsNullOrWhiteSpace(Frontmatter.Generated?.At)
            ? Frontmatter.Generated.At
            : Frontmatter.Timestamp;

        if (string.IsNullOrWhiteSpace(generatedRaw))
        {
            return validEvents;
        }

        var generatedAt = ConceptTimestamp.ParseOrNull(generatedRaw);
        if (generatedAt is null)
        {
            return [];
        }

        return validEvents
            .Where(e => ConceptTimestamp.ParseOrNull(e.At) >= generatedAt.Value)
            .ToArray();
    }

    /// <summary>Computes trust tier from current verification events per §5.3 and §7.</summary>
    public TrustTier GetTrustTier()
    {
        var current = GetCurrentVerifications();
        if (current.Count == 0)
        {
            return TrustTier.Unverified;
        }

        return current.Any(ev => Actor.TryParse(ev.By, out var actor) && actor.IsHuman)
            ? TrustTier.HumanReviewed
            : TrustTier.MachineConfirmed;
    }

    /// <summary>Parses <c>status</c> per §5.4 (absent/blank defaults to <see cref="LifecycleStatus.Stable"/>).</summary>
    public LifecycleStatus GetLifecycleStatus()
    {
        var raw = Frontmatter?.Status;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return LifecycleStatus.Stable;
        }

        return raw.Trim() switch
        {
            "stable" => LifecycleStatus.Stable,
            "draft" => LifecycleStatus.Draft,
            "deprecated" => LifecycleStatus.Deprecated,
            _ => LifecycleStatus.Unknown,
        };
    }

    /// <summary>True when lifecycle status is <see cref="LifecycleStatus.Stable"/> or <see cref="LifecycleStatus.Draft"/> (§5.4).</summary>
    public bool IsCurrent => GetLifecycleStatus() is LifecycleStatus.Stable or LifecycleStatus.Draft;

    /// <summary>
    /// Evaluates freshness from <c>stale_after</c> per §5.5 and §11.2:
    /// absent/blank yields <see cref="FreshnessState.Unknown"/>; malformed values are never fresh and yield <see cref="FreshnessState.Stale"/>.
    /// </summary>
    public FreshnessState GetFreshness(DateTimeOffset? now = null)
    {
        var raw = Frontmatter?.StaleAfter;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return FreshnessState.Unknown;
        }

        var staleAfter = ConceptTimestamp.ParseOrNull(raw);
        if (staleAfter is null)
        {
            return FreshnessState.Stale;
        }

        var clock = now ?? DateTimeOffset.UtcNow;
        return clock >= staleAfter.Value ? FreshnessState.Stale : FreshnessState.Fresh;
    }

    public ConceptOutline ExtractOutline()
    {
        var sections = new List<HeadingSection>();
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < Ast.Count; i++)
        {
            if (Ast[i] is not HeadingBlock heading)
            {
                continue;
            }

            var title = ExtractInlinePlainText(heading.Inline);
            if (title.Length == 0)
            {
                title = $"heading-{sections.Count + 1}";
            }

            var baseId = SlugifyHeading(title);
            var slug = EnsureUniqueSlug(baseId, usedIds);

            var bodyBlocks = Ast.Skip(i + 1).TakeWhile(b => b is not HeadingBlock).ToArray();
            var preview = string.Join(
                "\n",
                bodyBlocks
                    .OfType<ParagraphBlock>()
                    .Select(p => ExtractInlinePlainText(p.Inline))
                    .Where(text => text.Length > 0)
                    .Take(2));

            var lastBlock = bodyBlocks.Length > 0 ? bodyBlocks[^1] : heading;
            sections.Add(new HeadingSection(
                Id: slug,
                Title: title,
                Level: heading.Level,
                StartLine1Based: heading.Line + 1,
                EndLine1Based: Math.Max(heading.Line + 1, lastBlock.Line + 1),
                Preview: preview));
        }

        return new ConceptOutline(Id, Frontmatter?.Type, Frontmatter?.Title, sections);
    }

    public ConceptPreview ExtractPreview(int maxChars = 320)
    {
        var title = !string.IsNullOrWhiteSpace(Frontmatter?.Title)
            ? Frontmatter.Title.Trim()
            : Id?.Segments.LastOrDefault() ?? string.Empty;

        if (!string.IsNullOrWhiteSpace(Frontmatter?.Description))
        {
            var desc = Truncate(Frontmatter.Description.Trim(), maxChars);
            return new ConceptPreview(Id, Frontmatter.Type, title, desc, FromDescription: true);
        }

        var firstPara = Ast
            .Where(block => block is not YamlFrontMatterBlock)
            .OfType<ParagraphBlock>()
            .Select(p => ExtractInlinePlainText(p.Inline))
            .FirstOrDefault(text => text.Length > 0);

        return firstPara is not null
            ? new ConceptPreview(Id, Frontmatter?.Type, title, Truncate(firstPara, maxChars), FromDescription: false)
            : new ConceptPreview(Id, Frontmatter?.Type, title, Truncate(title, maxChars), FromDescription: false);
    }

    public ConceptLinks ExtractLinks()
    {
        var pathTargets = ExtractFrontmatterPathTargets(Frontmatter);

        var bodyTargets = Ast.Descendants()
            .Select(node => node switch
            {
                LinkInline link when !link.IsImage && !string.IsNullOrWhiteSpace(link.Url) =>
                    new ConceptLinkTarget(
                        link.Url,
                        link.IsAutoLink ? ConceptLinkOrigin.AutoLink : ConceptLinkOrigin.MarkdownLink,
                        null,
                        link.Line + 1),
                AutolinkInline auto when !string.IsNullOrWhiteSpace(auto.Url) =>
                    new ConceptLinkTarget(auto.Url, ConceptLinkOrigin.AutoLink, null, auto.Line + 1),
                _ => null,
            })
            .Where(t => t is not null)
            .Cast<ConceptLinkTarget>();

        var citations = Ast.Descendants()
            .OfType<FootnoteLink>()
            .Where(fn => !fn.IsBackLink && !string.IsNullOrWhiteSpace(fn.Footnote?.Label))
            .Select(fn => fn.Footnote!.Label!)
            .Select(raw => raw.StartsWith('^') ? raw[1..] : raw)
            .Where(label => label.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(c => c, StringComparer.Ordinal)
            .ToArray();

        return new ConceptLinks(Id, pathTargets.Concat(bodyTargets).ToArray(), citations);
    }

    /// <summary>
    /// Resolves computation specification for <c>type: Attested Computation</c> (§10.2–§10.3).
    /// Checks <c>Frontmatter.Computation</c> first, otherwise locates the first fenced code block
    /// inside a heading named <c>Computation</c> at any ATX level.
    /// </summary>
    public ComputationInfo? ExtractComputation()
    {
        if (!string.Equals(Frontmatter?.Type, "Attested Computation", StringComparison.Ordinal))
        {
            return null;
        }

        string? inlineCode = null;
        string? inlineLang = null;

        if (string.IsNullOrWhiteSpace(Frontmatter?.Computation))
        {
            var fenced = FindFirstComputationFence(Ast);
            if (fenced is not null)
            {
                inlineCode = fenced.Lines.ToString();
                inlineLang = string.IsNullOrWhiteSpace(fenced.Info) ? null : fenced.Info.Trim();
            }
        }

        return new ComputationInfo(
            Runtime: Frontmatter?.Runtime,
            ComputationPath: Frontmatter?.Computation,
            InlineCode: inlineCode,
            InlineLanguage: inlineLang,
            Parameters: Frontmatter?.Parameters ?? [],
            Executor: Frontmatter?.Executor,
            Attester: Frontmatter?.Attester);
    }

    public static string ExtractInlinePlainText(ContainerInline? container)
    {
        if (container is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var inline in container.Descendants())
        {
            switch (inline)
            {
                case LiteralInline lit:
                    sb.Append(lit.Content.AsSpan());
                    break;
                case CodeInline code:
                    sb.Append(code.Content);
                    break;
                case LineBreakInline:
                    sb.Append(' ');
                    break;
            }
        }

        return sb.ToString().Trim();
    }

    private static IEnumerable<ConceptLinkTarget> ExtractFrontmatterPathTargets(Frontmatter? fm)
    {
        if (fm is null)
        {
            yield break;
        }

        if (!string.IsNullOrWhiteSpace(fm.Resource))
        {
            yield return new ConceptLinkTarget(fm.Resource, ConceptLinkOrigin.PathField, "resource", null);
        }

        if (!string.IsNullOrWhiteSpace(fm.SupersededBy))
        {
            yield return new ConceptLinkTarget(fm.SupersededBy, ConceptLinkOrigin.PathField, "superseded_by", null);
        }

        if (!string.IsNullOrWhiteSpace(fm.Computation))
        {
            yield return new ConceptLinkTarget(fm.Computation, ConceptLinkOrigin.PathField, "computation", null);
        }

        if (!string.IsNullOrWhiteSpace(fm.Executor?.Resource))
        {
            yield return new ConceptLinkTarget(fm.Executor.Resource, ConceptLinkOrigin.PathField, "executor.resource", null);
        }

        if (!string.IsNullOrWhiteSpace(fm.Attester?.Resource))
        {
            yield return new ConceptLinkTarget(fm.Attester.Resource, ConceptLinkOrigin.PathField, "attester.resource", null);
        }

        if (fm.Sources is not null)
        {
            for (var i = 0; i < fm.Sources.Count; i++)
            {
                var res = fm.Sources[i].Resource;
                if (!string.IsNullOrWhiteSpace(res) && !res.Any(char.IsWhiteSpace))
                {
                    yield return new ConceptLinkTarget(res, ConceptLinkOrigin.PathField, $"sources[{i}].resource", null);
                }
            }
        }
    }

    private static FencedCodeBlock? FindFirstComputationFence(MarkdownDocument ast)
    {
        int? computationHeadingLevel = null;
        foreach (var block in ast)
        {
            if (block is HeadingBlock heading)
            {
                var text = ExtractInlinePlainText(heading.Inline);
                if (computationHeadingLevel is not null && heading.Level <= computationHeadingLevel.Value)
                {
                    return null;
                }

                if (computationHeadingLevel is null && string.Equals(text, "Computation", StringComparison.OrdinalIgnoreCase))
                {
                    computationHeadingLevel = heading.Level;
                }

                continue;
            }

            if (computationHeadingLevel is not null && block is FencedCodeBlock fenced)
            {
                return fenced;
            }
        }

        return null;
    }

    private static string EnsureUniqueSlug(string baseId, HashSet<string> usedIds)
    {
        var slug = baseId;
        var suffix = 2;
        while (!usedIds.Add(slug))
        {
            slug = $"{baseId}-{suffix}";
            suffix++;
        }

        return slug;
    }

    private static string SlugifyHeading(string title)
    {
        var sb = new StringBuilder(title.Length);
        var lastWasDash = false;
        foreach (var ch in title.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(ch);
                lastWasDash = false;
            }
            else if ((char.IsWhiteSpace(ch) || ch is '-' or '_') && sb.Length > 0 && !lastWasDash)
            {
                sb.Append('-');
                lastWasDash = true;
            }
        }

        var result = sb.ToString().Trim('-');
        return result.Length == 0 ? "section" : result;
    }

    private static string Truncate(string value, int maxChars)
    {
        if (maxChars <= 0 || value.Length <= maxChars)
        {
            return value;
        }

        return maxChars <= 3 ? value[..maxChars] : value[..(maxChars - 3)] + "...";
    }
}
