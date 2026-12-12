using Markdig;
using OpenKnowledgeFormat.Serialization;

namespace OpenKnowledgeFormat;

/// <summary>
/// Composable Markdown syntax profile for OKF documents (CommonMark, OKF Standard §4.2, GFM, or custom).
/// </summary>
public sealed class MarkdownFlavor
{
    private readonly Action<MarkdownPipelineBuilder> _configure;

    private MarkdownFlavor(string name, Action<MarkdownPipelineBuilder> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(configure);
        Name = name;
        _configure = configure;
    }

    public string Name { get; }

    /// <summary>Strict CommonMark + YAML frontmatter.</summary>
    public static MarkdownFlavor CommonMark { get; } = new("commonmark", static _ => { });

    /// <summary>OKF v0.3 baseline (§4.2): CommonMark + YAML frontmatter + GFM pipe tables + <c>[^label]</c> footnotes.</summary>
    public static MarkdownFlavor OkfStandard { get; } = new(
        "okf-standard",
        static b => b.UsePipeTables().UseFootnotes());

    /// <summary>GitHub Flavored Markdown + OKF footnotes: pipe tables, task lists, autolinks, emphasis extras, footnotes.</summary>
    public static MarkdownFlavor GitHubFlavored { get; } = new(
        "gfm",
        static b => b.UsePipeTables().UseFootnotes().UseAutoLinks().UseTaskLists().UseEmphasisExtras());

    /// <summary>Default flavor used when none is configured (<see cref="GitHubFlavored"/>).</summary>
    public static MarkdownFlavor Default => GitHubFlavored;

    public static MarkdownFlavor Custom(string name, Action<MarkdownPipelineBuilder> configure) =>
        new(name, configure);

    public static MarkdownFlavor FromName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return name.Trim().ToLowerInvariant() switch
        {
            "commonmark" or "cm" => CommonMark,
            "okf" or "okf-standard" or "okf_standard" => OkfStandard,
            "gfm" or "github" or "github-flavored" or "github_flavored" => GitHubFlavored,
            _ => throw new ArgumentException($"Unknown markdown flavor '{name}'. Expected 'commonmark', 'okf-standard', or 'gfm'.", nameof(name)),
        };
    }

    /// <summary>Creates a derived flavor with additional Markdig extensions.</summary>
    public MarkdownFlavor WithExtensions(Action<MarkdownPipelineBuilder> configure, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return new MarkdownFlavor(
            name ?? $"{Name}+custom",
            builder =>
            {
                _configure(builder);
                configure(builder);
            });
    }

    /// <summary>Builds an immutable <see cref="MarkdownPipeline"/> with trivia tracking and YAML frontmatter enabled.</summary>
    public MarkdownPipeline BuildPipeline()
    {
        var builder = new MarkdownPipelineBuilder()
            .EnableTrackTrivia()
            .UseYamlFrontMatter();

        _configure(builder);
        builder.DocumentProcessed += OkfMarkdownPipeline.NormalizePipeTableTrivia;
        return builder.Build();
    }
}
