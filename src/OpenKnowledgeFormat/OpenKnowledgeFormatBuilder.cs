using Markdig;

namespace OpenKnowledgeFormat;

/// <summary>Resolved configuration for <c>OpenKnowledgeFormat</c> services.</summary>
public sealed class OpenKnowledgeFormatOptions
{
    public MarkdownFlavor Flavor { get; init; } = MarkdownFlavor.Default;

    public IReadOnlyList<KnowledgeProfile> Profiles { get; init; } = [];
}

/// <summary>
/// Fluent configuration builder for <see cref="OpenKnowledgeFormatServiceCollectionExtensions.AddOpenKnowledgeFormat"/>.
/// </summary>
public sealed class OpenKnowledgeFormatBuilder
{
    private readonly List<KnowledgeProfile> _profiles = [];
    private MarkdownFlavor _flavor = MarkdownFlavor.Default;
    private Action<MarkdownPipelineBuilder>? _extraMarkdownConfig;

    public OpenKnowledgeFormatBuilder UseFlavor(MarkdownFlavor flavor)
    {
        _flavor = flavor ?? throw new ArgumentNullException(nameof(flavor));
        return this;
    }

    public OpenKnowledgeFormatBuilder UseCommonMark() => UseFlavor(MarkdownFlavor.CommonMark);

    public OpenKnowledgeFormatBuilder UseOkfStandard() => UseFlavor(MarkdownFlavor.OkfStandard);

    public OpenKnowledgeFormatBuilder UseGfm() => UseFlavor(MarkdownFlavor.GitHubFlavored);

    public OpenKnowledgeFormatBuilder ConfigureMarkdown(Action<MarkdownPipelineBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _extraMarkdownConfig += configure;
        return this;
    }

    public OpenKnowledgeFormatBuilder UseProfile(KnowledgeProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        _profiles.Add(profile);
        if (profile.MarkdownFlavor is not null)
        {
            _flavor = profile.MarkdownFlavor;
        }

        return this;
    }

    public OpenKnowledgeFormatBuilder UseProfile<TProfile>(
        string? name = null,
        MarkdownFlavor? markdownFlavor = null,
        IEnumerable<string>? allowedTypes = null) where TProfile : class =>
        UseProfile(KnowledgeProfile.FromType<TProfile>(name, markdownFlavor, allowedTypes));

    public OpenKnowledgeFormatBuilder UseProfileFromFile(string path) =>
        UseProfile(KnowledgeProfile.FromFile(path));

    internal OpenKnowledgeFormatOptions BuildOptions()
    {
        var effectiveFlavor = _extraMarkdownConfig is null
            ? _flavor
            : _flavor.WithExtensions(_extraMarkdownConfig);

        return new OpenKnowledgeFormatOptions
        {
            Flavor = effectiveFlavor,
            Profiles = _profiles.ToArray(),
        };
    }
}
