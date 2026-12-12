using System.Collections.ObjectModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharpYaml;
using SharpYaml.Serialization;

namespace OpenKnowledgeFormat.Serialization;

/// <summary>
/// YAML 1.2 Core Schema serializer for OKF frontmatter and typed extension projections.
/// Keeps mutable SharpYaml binding DTOs internal to the serialization boundary so the public domain model stays immutable.
/// </summary>
public static class FrontmatterYamlSerializer
{
    public static YamlSerializerOptions CreateDefaultOptions() => new()
    {
        Schema = YamlSchemaKind.Core,
        DuplicateKeyHandling = YamlDuplicateKeyHandling.Error,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = YamlIgnoreCondition.WhenWritingNull,
        Converters =
        [
            new SingleOrListYamlConverter<string>(),
            new SingleOrListYamlConverter<SourceEntryDto>(),
            new SingleOrListYamlConverter<VerifiedEventDto>(),
            new SingleOrListYamlConverter<ParameterDefinitionDto>(),
        ],
    };

    public static YamlSerializerOptions DefaultOptions { get; } = CreateDefaultOptions();

    public static Frontmatter? Deserialize(string? yaml, YamlSerializerOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return null;
        }

        var dto = YamlSerializer.Deserialize<FrontmatterDto>(yaml, options ?? DefaultOptions);
        return dto?.ToDomain();
    }

    public static bool TryDeserialize(string? yaml, out Frontmatter? frontmatter, YamlSerializerOptions? options = null)
    {
        frontmatter = null;
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return false;
        }

        try
        {
            frontmatter = Deserialize(yaml, options);
            return frontmatter is not null;
        }
        catch
        {
            frontmatter = null;
            return false;
        }
    }

    public static string Serialize(Frontmatter frontmatter, YamlSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(frontmatter);
        var dto = FrontmatterDto.FromDomain(frontmatter);
        return YamlSerializer.Serialize(dto, options ?? DefaultOptions).TrimEnd('\r', '\n');
    }

    internal static BundleMetadata? DeserializeBundleMetadata(string? yaml, YamlSerializerOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return null;
        }

        var dto = YamlSerializer.Deserialize<BundleMetadataDto>(yaml, options ?? DefaultOptions);
        return dto?.ToDomain();
    }

    internal static string SerializeBundleMetadata(BundleMetadata metadata, YamlSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        var dto = BundleMetadataDto.FromDomain(metadata);
        return YamlSerializer.Serialize(dto, options ?? DefaultOptions).TrimEnd('\r', '\n');
    }

    internal static TProfile? DeserializeExtension<TProfile>(
        IReadOnlyDictionary<string, object?>? extensions,
        YamlSerializerOptions? options = null) where TProfile : class
    {
        if (extensions is null || extensions.Count == 0)
        {
            return null;
        }

        var opts = options ?? DefaultOptions;
        var yaml = YamlSerializer.Serialize(extensions, opts);
        return YamlSerializer.Deserialize<TProfile>(yaml, opts);
    }

    internal static IReadOnlyDictionary<string, object?> MergeExtensionCopy<TProfile>(
        IReadOnlyDictionary<string, object?>? extensions,
        TProfile profile,
        YamlSerializerOptions? options = null) where TProfile : class
    {
        var opts = options ?? DefaultOptions;
        var next = extensions is null
            ? new Dictionary<string, object?>(StringComparer.Ordinal)
            : new Dictionary<string, object?>(extensions, StringComparer.Ordinal);

        var profileYaml = YamlSerializer.Serialize(profile, opts);
        var profileMap = YamlSerializer.Deserialize<Dictionary<string, object?>>(profileYaml, opts);
        if (profileMap is null)
        {
            return FreezeDict(next) ?? ReadOnlyDictionary<string, object?>.Empty;
        }

        var naming = opts.PropertyNamingPolicy ?? JsonNamingPolicy.SnakeCaseLower;
        foreach (var prop in typeof(TProfile).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead)
            {
                continue;
            }

            var yamlName = prop.GetCustomAttribute<YamlPropertyNameAttribute>(inherit: true)?.Name
                ?? prop.GetCustomAttribute<JsonPropertyNameAttribute>(inherit: true)?.Name
                ?? naming.ConvertName(prop.Name);

            if (!profileMap.ContainsKey(yamlName))
            {
                next.Remove(yamlName);
            }
        }

        foreach (var kv in profileMap)
        {
            next[kv.Key] = kv.Value;
        }

        return FreezeDict(next) ?? ReadOnlyDictionary<string, object?>.Empty;
    }

    private static IReadOnlyList<T>? FreezeList<T>(IEnumerable<T>? items) =>
        items is null ? null : items.ToArray();

    private static IReadOnlyDictionary<string, object?>? FreezeDict(IDictionary<string, object?>? map) =>
        map is null || map.Count == 0
            ? null
            : new ReadOnlyDictionary<string, object?>(new Dictionary<string, object?>(map, StringComparer.Ordinal));

    private static Dictionary<string, object?>? ToMutableDict(IReadOnlyDictionary<string, object?>? map) =>
        map is null || map.Count == 0
            ? null
            : new Dictionary<string, object?>(map, StringComparer.Ordinal);

    internal sealed class FrontmatterDto
    {
        public string? Type { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Resource { get; set; }
        public List<string>? Tags { get; set; }
        public List<SourceEntryDto>? Sources { get; set; }
        public UsageWindowDto? UsageWindow { get; set; }
        public GeneratedEventDto? Generated { get; set; }
        public List<VerifiedEventDto>? Verified { get; set; }
        public string? Status { get; set; }
        public string? SupersededBy { get; set; }
        public string? StaleAfter { get; set; }
        public string? Runtime { get; set; }
        public List<ParameterDefinitionDto>? Parameters { get; set; }
        public string? Computation { get; set; }
        public ExecutorSpecDto? Executor { get; set; }
        public AttesterSpecDto? Attester { get; set; }
        public string? Timestamp { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public Frontmatter ToDomain() => new()
        {
            Type = Type,
            Title = Title,
            Description = Description,
            Resource = Resource,
            Tags = FreezeList(Tags),
            Sources = Sources?.Select(s => s.ToDomain()).ToArray(),
            UsageWindow = UsageWindow?.ToDomain(),
            Generated = Generated?.ToDomain(),
            Verified = Verified?.Select(v => v.ToDomain()).ToArray(),
            Status = Status,
            SupersededBy = SupersededBy,
            StaleAfter = StaleAfter,
            Runtime = Runtime,
            Parameters = Parameters?.Select(p => p.ToDomain()).ToArray(),
            Computation = Computation,
            Executor = Executor?.ToDomain(),
            Attester = Attester?.ToDomain(),
            Timestamp = Timestamp,
            Extensions = FreezeDict(Extensions),
        };

        public static FrontmatterDto FromDomain(Frontmatter fm) => new()
        {
            Type = fm.Type,
            Title = fm.Title,
            Description = fm.Description,
            Resource = fm.Resource,
            Tags = fm.Tags?.ToList(),
            Sources = fm.Sources?.Select(SourceEntryDto.FromDomain).ToList(),
            UsageWindow = fm.UsageWindow is null ? null : UsageWindowDto.FromDomain(fm.UsageWindow),
            Generated = fm.Generated is null ? null : GeneratedEventDto.FromDomain(fm.Generated),
            Verified = fm.Verified?.Select(VerifiedEventDto.FromDomain).ToList(),
            Status = fm.Status,
            SupersededBy = fm.SupersededBy,
            StaleAfter = fm.StaleAfter,
            Runtime = fm.Runtime,
            Parameters = fm.Parameters?.Select(ParameterDefinitionDto.FromDomain).ToList(),
            Computation = fm.Computation,
            Executor = fm.Executor is null ? null : ExecutorSpecDto.FromDomain(fm.Executor),
            Attester = fm.Attester is null ? null : AttesterSpecDto.FromDomain(fm.Attester),
            Timestamp = fm.Timestamp,
            Extensions = ToMutableDict(fm.Extensions),
        };
    }

    internal sealed class UsageWindowDto
    {
        public string? From { get; set; }
        public string? To { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public UsageWindow ToDomain() => new() { From = From, To = To, Extensions = FreezeDict(Extensions) };

        public static UsageWindowDto FromDomain(UsageWindow w) =>
            new() { From = w.From, To = w.To, Extensions = ToMutableDict(w.Extensions) };
    }

    internal sealed class SourceEntryDto
    {
        public string? Id { get; set; }
        public string? Resource { get; set; }
        public string? Title { get; set; }
        public string? Author { get; set; }
        public long? UsageCount { get; set; }
        public string? LastModified { get; set; }
        public UsageWindowDto? UsageWindow { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public SourceEntry ToDomain() => new()
        {
            Id = Id,
            Resource = Resource,
            Title = Title,
            Author = Author,
            UsageCount = UsageCount,
            LastModified = LastModified,
            UsageWindow = UsageWindow?.ToDomain(),
            Extensions = FreezeDict(Extensions),
        };

        public static SourceEntryDto FromDomain(SourceEntry s) => new()
        {
            Id = s.Id,
            Resource = s.Resource,
            Title = s.Title,
            Author = s.Author,
            UsageCount = s.UsageCount,
            LastModified = s.LastModified,
            UsageWindow = s.UsageWindow is null ? null : UsageWindowDto.FromDomain(s.UsageWindow),
            Extensions = ToMutableDict(s.Extensions),
        };
    }

    internal sealed class GeneratedEventDto
    {
        public string? By { get; set; }
        public string? At { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public GeneratedEvent ToDomain() => new() { By = By, At = At, Extensions = FreezeDict(Extensions) };

        public static GeneratedEventDto FromDomain(GeneratedEvent g) =>
            new() { By = g.By, At = g.At, Extensions = ToMutableDict(g.Extensions) };
    }

    internal sealed class VerifiedEventDto
    {
        public string? By { get; set; }
        public string? At { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public VerifiedEvent ToDomain() => new() { By = By, At = At, Extensions = FreezeDict(Extensions) };

        public static VerifiedEventDto FromDomain(VerifiedEvent v) =>
            new() { By = v.By, At = v.At, Extensions = ToMutableDict(v.Extensions) };
    }

    internal sealed class ParameterDefinitionDto
    {
        public string? Name { get; set; }
        public string? Type { get; set; }
        public bool? Required { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public ParameterDefinition ToDomain() =>
            new() { Name = Name, Type = Type, Required = Required, Extensions = FreezeDict(Extensions) };

        public static ParameterDefinitionDto FromDomain(ParameterDefinition p) =>
            new() { Name = p.Name, Type = p.Type, Required = p.Required, Extensions = ToMutableDict(p.Extensions) };
    }

    internal sealed class ExecutorSpecDto
    {
        public string? Resource { get; set; }
        public List<string>? Receipt { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public ExecutorSpec ToDomain() =>
            new() { Resource = Resource, Receipt = FreezeList(Receipt), Extensions = FreezeDict(Extensions) };

        public static ExecutorSpecDto FromDomain(ExecutorSpec e) =>
            new() { Resource = e.Resource, Receipt = e.Receipt?.ToList(), Extensions = ToMutableDict(e.Extensions) };
    }

    internal sealed class AttesterSpecDto
    {
        public string? Resource { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public AttesterSpec ToDomain() => new() { Resource = Resource, Extensions = FreezeDict(Extensions) };

        public static AttesterSpecDto FromDomain(AttesterSpec a) =>
            new() { Resource = a.Resource, Extensions = ToMutableDict(a.Extensions) };
    }

    internal sealed class BundleMetadataDto
    {
        public string? OkfVersion { get; set; }
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? License { get; set; }

        [YamlExtensionData]
        public Dictionary<string, object?>? Extensions { get; set; }

        public BundleMetadata ToDomain() => new()
        {
            OkfVersion = OkfVersion,
            Title = Title,
            Description = Description,
            License = License,
            Extensions = FreezeDict(Extensions),
        };

        public static BundleMetadataDto FromDomain(BundleMetadata m) => new()
        {
            OkfVersion = m.OkfVersion,
            Title = m.Title,
            Description = m.Description,
            License = m.License,
            Extensions = ToMutableDict(m.Extensions),
        };
    }
}
