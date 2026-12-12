using Markdig;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenKnowledgeFormat.Serialization;
using SharpYaml;

namespace OpenKnowledgeFormat;

/// <summary>
/// Dependency injection registration for <c>OpenKnowledgeFormat</c> (ADR 028 §3).
/// Supports configuring Markdown flavors (<see cref="MarkdownFlavor"/>) and OKF profiles (<see cref="KnowledgeProfile"/>).
/// </summary>
public static class OpenKnowledgeFormatServiceCollectionExtensions
{
    public static IServiceCollection AddOpenKnowledgeFormat(
        this IServiceCollection services,
        Action<OpenKnowledgeFormatBuilder>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = new OpenKnowledgeFormatBuilder();
        configure?.Invoke(builder);
        var options = builder.BuildOptions();

        services.TryAddSingleton(options);
        services.TryAddSingleton<MarkdownFlavor>(_ => options.Flavor);
        services.TryAddSingleton<IReadOnlyList<KnowledgeProfile>>(_ => options.Profiles);
        services.TryAddSingleton<MarkdownPipeline>(sp => sp.GetRequiredService<MarkdownFlavor>().BuildPipeline());
        services.TryAddSingleton<YamlSerializerOptions>(_ => FrontmatterYamlSerializer.DefaultOptions);
        services.TryAddSingleton<IConceptFormatReader>(sp =>
            new ConceptFormatReader(
                sp.GetRequiredService<MarkdownPipeline>(),
                sp.GetRequiredService<YamlSerializerOptions>()));
        services.TryAddSingleton<IBundleValidator>(sp =>
            new BundleValidator(
                sp.GetRequiredService<MarkdownPipeline>(),
                sp.GetRequiredService<YamlSerializerOptions>(),
                sp.GetRequiredService<IReadOnlyList<KnowledgeProfile>>()));
        services.TryAddSingleton<IBundleScanner>(sp =>
            new BundleScanner(sp.GetRequiredService<IConceptFormatReader>()));

        return services;
    }
}
