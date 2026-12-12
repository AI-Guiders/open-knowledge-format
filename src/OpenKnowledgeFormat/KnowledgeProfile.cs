using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenKnowledgeFormat.Serialization;
using SharpYaml;
using SharpYaml.Serialization;

namespace OpenKnowledgeFormat;

/// <summary>
/// Declarative or code-defined OKF extension profile describing recognized frontmatter extension keys,
/// optional required keys / allowed concept types, and an optional preferred <see cref="MarkdownFlavor"/>.
/// </summary>
public sealed class KnowledgeProfile
{
    public KnowledgeProfile(
        string name,
        MarkdownFlavor? markdownFlavor = null,
        IEnumerable<string>? extensionKeys = null,
        IEnumerable<string>? requiredExtensionKeys = null,
        IEnumerable<string>? allowedTypes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        MarkdownFlavor = markdownFlavor;
        ExtensionKeys = new HashSet<string>(extensionKeys ?? [], StringComparer.Ordinal);
        RequiredExtensionKeys = new HashSet<string>(requiredExtensionKeys ?? [], StringComparer.Ordinal);
        AllowedTypes = new HashSet<string>(allowedTypes ?? [], StringComparer.Ordinal);
    }

    public string Name { get; }

    public MarkdownFlavor? MarkdownFlavor { get; }

    public IReadOnlySet<string> ExtensionKeys { get; }

    public IReadOnlySet<string> RequiredExtensionKeys { get; }

    public IReadOnlySet<string> AllowedTypes { get; }

    public static KnowledgeProfile Create(
        string name,
        MarkdownFlavor? markdownFlavor = null,
        IEnumerable<string>? extensionKeys = null,
        IEnumerable<string>? requiredExtensionKeys = null,
        IEnumerable<string>? allowedTypes = null) =>
        new(name, markdownFlavor, extensionKeys, requiredExtensionKeys, allowedTypes);

    /// <summary>
    /// Builds a <see cref="KnowledgeProfile"/> from a C# extension DTO type <typeparamref name="TProfile"/>,
    /// inspecting <see cref="YamlPropertyNameAttribute"/>, <see cref="JsonPropertyNameAttribute"/>,
    /// <see cref="YamlRequiredAttribute"/>, <see cref="RequiredMemberAttribute"/>, and <c>SnakeCaseLower</c> naming.
    /// </summary>
    public static KnowledgeProfile FromType<TProfile>(
        string? name = null,
        MarkdownFlavor? markdownFlavor = null,
        IEnumerable<string>? allowedTypes = null) where TProfile : class
    {
        var type = typeof(TProfile);
        var naming = FrontmatterYamlSerializer.DefaultOptions.PropertyNamingPolicy ?? JsonNamingPolicy.SnakeCaseLower;
        var extensionKeys = new HashSet<string>(StringComparer.Ordinal);
        var requiredKeys = new HashSet<string>(StringComparer.Ordinal);

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead)
            {
                continue;
            }

            if (prop.IsDefined(typeof(YamlIgnoreAttribute), inherit: true)
                || prop.IsDefined(typeof(JsonIgnoreAttribute), inherit: true)
                || prop.IsDefined(typeof(YamlExtensionDataAttribute), inherit: true)
                || prop.IsDefined(typeof(JsonExtensionDataAttribute), inherit: true))
            {
                continue;
            }

            var yamlName = prop.GetCustomAttribute<YamlPropertyNameAttribute>(inherit: true)?.Name
                ?? prop.GetCustomAttribute<JsonPropertyNameAttribute>(inherit: true)?.Name
                ?? naming.ConvertName(prop.Name);

            extensionKeys.Add(yamlName);

            if (prop.IsDefined(typeof(YamlRequiredAttribute), inherit: true)
                || prop.IsDefined(typeof(RequiredAttribute), inherit: true)
                || prop.IsDefined(typeof(RequiredMemberAttribute), inherit: true))
            {
                requiredKeys.Add(yamlName);
            }
        }

        return new KnowledgeProfile(
            name ?? type.Name,
            markdownFlavor,
            extensionKeys,
            requiredKeys,
            allowedTypes);
    }

    /// <summary>
    /// Loads a <see cref="KnowledgeProfile"/> from a <c>.yaml</c>, <c>.yml</c>, or <c>.json</c> profile file.
    /// </summary>
    public static KnowledgeProfile FromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException($"OKF profile file not found: '{fullPath}'.", fullPath);
        }

        var content = File.ReadAllText(fullPath, Encoding.UTF8);
        var ext = Path.GetExtension(fullPath);

        ProfileFileDocument? doc;
        if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase))
        {
            doc = JsonSerializer.Deserialize<ProfileFileDocument>(content, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                PropertyNameCaseInsensitive = true,
            });
        }
        else
        {
            doc = YamlSerializer.Deserialize<ProfileFileDocument>(content, FrontmatterYamlSerializer.DefaultOptions);
        }

        if (doc is null)
        {
            throw new InvalidDataException($"OKF profile file '{fullPath}' is empty or invalid.");
        }

        var flavor = !string.IsNullOrWhiteSpace(doc.MarkdownFlavor)
            ? MarkdownFlavor.FromName(doc.MarkdownFlavor)
            : null;

        var allKeys = new HashSet<string>(doc.ExtensionKeys ?? [], StringComparer.Ordinal);
        if (doc.RequiredExtensionKeys is not null)
        {
            foreach (var rk in doc.RequiredExtensionKeys)
            {
                allKeys.Add(rk);
            }
        }

        var profileName = !string.IsNullOrWhiteSpace(doc.Name)
            ? doc.Name!
            : Path.GetFileNameWithoutExtension(fullPath);

        return new KnowledgeProfile(
            profileName,
            flavor,
            allKeys,
            doc.RequiredExtensionKeys,
            doc.AllowedTypes);
    }

    private sealed class ProfileFileDocument
    {
        public string? Name { get; set; }
        public string? MarkdownFlavor { get; set; }
        public List<string>? ExtensionKeys { get; set; }
        public List<string>? RequiredExtensionKeys { get; set; }
        public List<string>? AllowedTypes { get; set; }
    }
}
