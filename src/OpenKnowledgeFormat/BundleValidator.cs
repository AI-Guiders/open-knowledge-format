using System.Text.RegularExpressions;
using Markdig;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using OpenKnowledgeFormat.Serialization;
using SharpYaml;

namespace OpenKnowledgeFormat;

/// <summary>
/// Checks an OKF v0.3 bundle for conformance (§11.1) and spec compliance (§3–§10) using
/// pure functional rules over <see cref="BundleContent"/>, Markdig AST, and SharpYaml Core Schema.
/// </summary>
public sealed partial class BundleValidator : IBundleValidator
{
    private static readonly Regex SpdxRegex = CreateSpdxRegex();
    private static readonly HashSet<string> KnownFrontmatterKeys = new(StringComparer.Ordinal)
    {
        "type", "title", "description", "resource", "tags", "sources", "usage_window",
        "generated", "verified", "status", "superseded_by", "stale_after", "runtime",
        "parameters", "computation", "executor", "attester", "timestamp",
    };

    private readonly MarkdownPipeline _pipeline;
    private readonly YamlSerializerOptions _yamlOptions;
    private readonly IReadOnlyList<KnowledgeProfile> _profiles;
    private readonly HashSet<string> _profileExtensionKeys;

    public static BundleValidator Default { get; } = new();

    public BundleValidator(
        MarkdownPipeline? pipeline = null,
        YamlSerializerOptions? yamlOptions = null,
        IReadOnlyList<KnowledgeProfile>? profiles = null)
    {
        _pipeline = pipeline ?? OkfMarkdownPipeline.Default;
        _yamlOptions = yamlOptions ?? FrontmatterYamlSerializer.DefaultOptions;
        _profiles = profiles ?? [];
        _profileExtensionKeys = new HashSet<string>(
            _profiles.SelectMany(p => p.ExtensionKeys),
            StringComparer.Ordinal);
    }

    public BundleValidationResult Validate(string bundleRoot, BundleValidationOptions? options = null)
    {
        var bundle = BundleContent.LoadFromDirectory(bundleRoot);
        return Validate(bundle, options);
    }

    public BundleValidationResult Validate(BundleContent bundle, BundleValidationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(bundle);

        var now = options?.Now ?? DateTimeOffset.UtcNow;
        var rootIndexFile = bundle.Files.FirstOrDefault(f =>
            string.Equals(BundleContent.NormalizeRelative(f.RelativePath), "index.md", StringComparison.Ordinal));

        var okfVersion = rootIndexFile is null ? null : ReadRootOkfVersion(rootIndexFile.Content);
        var allowRootFallback = ShouldAllowRootFallback(okfVersion);

        var rootIndexMissing = rootIndexFile is null
            ? new[]
            {
                new ValidationFinding(
                    ".",
                    null,
                    ValidationSeverity.Warning,
                    "W125",
                    "add a bundle-root index.md with okf_version: \"0.3\" (section 8.1)")
            }
            : Array.Empty<ValidationFinding>();

        var orderedFiles = bundle.Files
            .OrderBy(f => BundleContent.NormalizeRelative(f.RelativePath), StringComparer.Ordinal)
            .ToArray();
        var perFile = new FileValidationOutcome[orderedFiles.Length];
        if (orderedFiles.Length > 32)
        {
            Parallel.For(0, orderedFiles.Length, i =>
            {
                perFile[i] = ValidateFile(bundle, orderedFiles[i], now, allowRootFallback);
            });
        }
        else
        {
            for (var i = 0; i < orderedFiles.Length; i++)
            {
                perFile[i] = ValidateFile(bundle, orderedFiles[i], now, allowRootFallback);
            }
        }

        var findings = rootIndexMissing
            .Concat(perFile.SelectMany(r => r.Findings))
            .ToArray();

        return new BundleValidationResult(
            bundle.BundleRoot,
            okfVersion,
            perFile.Length,
            perFile.Count(r => r.IsConcept),
            findings);
    }

    private sealed record FileValidationOutcome(bool IsConcept, IReadOnlyList<ValidationFinding> Findings);

    private FileValidationOutcome ValidateFile(
        BundleContent bundle,
        BundleFile file,
        DateTimeOffset now,
        bool allowRootFallback)
    {
        var relPath = BundleContent.NormalizeRelative(file.RelativePath);
        var fileName = relPath.Split('/')[^1];

        if (string.Equals(fileName, "index.md", StringComparison.Ordinal))
        {
            return new FileValidationOutcome(false, ValidateIndex(bundle, relPath, file.Content, allowRootFallback).ToArray());
        }

        if (string.Equals(fileName, "log.md", StringComparison.Ordinal))
        {
            return new FileValidationOutcome(false, ValidateLog(relPath, file.Content).ToArray());
        }

        return ValidateConcept(bundle, relPath, file.Content, now, allowRootFallback);
    }

    private string? ReadRootOkfVersion(string content)
    {
        var ast = Markdown.Parse(content, _pipeline);
        if (ast.Count == 0 || ast[0] is not YamlFrontMatterBlock fmBlock)
        {
            return null;
        }

        try
        {
            var raw = YamlSerializer.Deserialize<Dictionary<string, object?>>(fmBlock.Lines.ToString(), _yamlOptions);
            if (raw is not null && raw.TryGetValue("okf_version", out var v) && v is not null)
            {
                return v.ToString();
            }
        }
        catch
        {
            // Reported during ValidateIndex.
        }

        return null;
    }

    private static bool ShouldAllowRootFallback(string? okfVersion)
    {
        if (string.IsNullOrWhiteSpace(okfVersion))
        {
            return true;
        }

        var parts = okfVersion.Split('.');
        if (parts.Length >= 2 && int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor))
        {
            return major == 0 && minor <= 2;
        }

        return true;
    }

    private IEnumerable<ValidationFinding> ValidateIndex(
        BundleContent bundle,
        string relPath,
        string text,
        bool allowRootFallback)
    {
        var ast = Markdown.Parse(text, _pipeline);
        var isRoot = string.Equals(relPath, "index.md", StringComparison.Ordinal);

        var hasFm = ast.Count > 0 && ast[0] is YamlFrontMatterBlock;
        if (!isRoot)
        {
            if (hasFm || StartsWithFrontmatterFence(text))
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Error,
                    "E004",
                    "an index.md below the bundle root has no frontmatter (section 8)");
            }

            yield break;
        }

        var rawParse = ParseFrontmatterRaw(relPath, text, ast);
        foreach (var finding in rawParse.Findings)
        {
            yield return finding;
        }

        if (!rawParse.Succeeded)
        {
            yield break;
        }

        if (rawParse.RawMap is null)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W125",
                "give the root index.md frontmatter with okf_version: \"0.3\" (section 8.1)");
            yield break;
        }

        var rawMap = rawParse.RawMap;
        if (!rawMap.TryGetValue("okf_version", out var verObj) || verObj is null || string.IsNullOrWhiteSpace(verObj.ToString()))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W125",
                "add okf_version: \"0.3\" to the root index.md (section 8.1)");
        }
        else if (verObj is not string)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W117",
                $"quote okf_version as a string, for example \"0.3\" (section 8.1); found '{verObj}'");
        }

        if (rawMap.TryGetValue("license", out var licObj) && licObj is string lic && !string.IsNullOrWhiteSpace(lic))
        {
            if (!SpdxRegex.IsMatch(lic)
                && BundlePathResolver.ResolveInBundle(bundle, relPath, lic, isPathField: true, allowRootFallback).Kind == PathResolutionKind.Missing)
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W116",
                    $"license '{lic}' is not an SPDX expression or a file in the bundle (section 8.1)");
            }
        }
    }

    private IEnumerable<ValidationFinding> ValidateLog(string relPath, string text)
    {
        var log = BundleLog.Parse(text, _pipeline);
        if (log.HasFrontmatter || StartsWithFrontmatterFence(text))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Error,
                "E006",
                "log.md has no frontmatter (section 9)");
        }

        DateOnly? previousDate = null;
        foreach (var section in log.Sections)
        {
            if (section.Date is null)
            {
                yield return new ValidationFinding(
                    relPath,
                    section.Line1Based,
                    ValidationSeverity.Error,
                    "E005",
                    $"a log.md date heading must be YYYY-MM-DD (section 9); found '{section.HeadingText}'");
                continue;
            }

            if (previousDate is not null && section.Date.Value > previousDate.Value)
            {
                yield return new ValidationFinding(
                    relPath,
                    section.Line1Based,
                    ValidationSeverity.Warning,
                    "W118",
                    $"log.md puts the newest date first (section 9); {section.HeadingText} follows {previousDate.Value:yyyy-MM-dd}");
            }

            previousDate = section.Date;
        }
    }

    private FileValidationOutcome ValidateConcept(
        BundleContent bundle,
        string relPath,
        string text,
        DateTimeOffset now,
        bool allowRootFallback)
    {
        var ast = Markdown.Parse(text, _pipeline);
        var rawParse = ParseFrontmatterRaw(relPath, text, ast);
        if (!rawParse.Succeeded)
        {
            return new FileValidationOutcome(false, rawParse.Findings);
        }

        if (rawParse.RawMap is null)
        {
            return new FileValidationOutcome(
                false,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W120",
                        "not a concept: the file has no frontmatter (section 3.2)")
                ]);
        }

        Frontmatter? fm;
        try
        {
            var fmBlock = (YamlFrontMatterBlock)ast[0];
            fm = FrontmatterYamlSerializer.Deserialize(fmBlock.Lines.ToString(), _yamlOptions);
        }
        catch (YamlException ex)
        {
            return new FileValidationOutcome(
                false,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Error,
                        "E002",
                        $"frontmatter does not parse as a YAML mapping: {ex.Message} (section 4)")
                ]);
        }

        if (fm is null || string.IsNullOrWhiteSpace(fm.Type))
        {
            return new FileValidationOutcome(
                false,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W120",
                        "not a concept: the frontmatter has no non-empty type (section 3.2)")
                ]);
        }

        var rawMap = rawParse.RawMap;
        var (generatedAt, generatedFindings) = CheckGenerated(relPath, rawMap, fm);
        var (sourceIds, sourceFindings) = CheckSources(bundle, relPath, fm, allowRootFallback);

        var resourceFindings = !string.IsNullOrWhiteSpace(fm.Resource)
            ? CheckPathField(bundle, relPath, "resource", fm.Resource, allowRootFallback)
            : [];

        var computationFindings = string.Equals(fm.Type, "Attested Computation", StringComparison.Ordinal)
            ? CheckComputation(bundle, relPath, rawMap, fm, ast, allowRootFallback)
            : [];

        var unknownNoPrefix = rawMap.Keys
            .Where(k => !KnownFrontmatterKeys.Contains(k)
                        && !_profileExtensionKeys.Contains(k)
                        && !k.StartsWith("x-", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToArray();

        var unknownKeyFindings = unknownNoPrefix.Length > 0
            ? new[]
            {
                new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Info,
                    "I203",
                    $"extension keys without the x- prefix: {string.Join(", ", unknownNoPrefix)} (section 4.1)")
            }
            : Array.Empty<ValidationFinding>();

        var allFindings = CheckStringFields(relPath, rawMap)
            .Concat(CheckTagsShape(relPath, rawMap))
            .Concat(CheckLifecycle(bundle, relPath, fm, allowRootFallback))
            .Concat(generatedFindings)
            .Concat(CheckVerified(relPath, fm, generatedAt))
            .Concat(sourceFindings)
            .Concat(CheckStaleAfter(relPath, fm, now))
            .Concat(resourceFindings)
            .Concat(CheckBodyLinksAndFootnotes(bundle, relPath, ast, sourceIds, allowRootFallback))
            .Concat(computationFindings)
            .Concat(CheckProfiles(relPath, rawMap, fm))
            .Concat(unknownKeyFindings)
            .ToArray();

        return new FileValidationOutcome(true, allFindings);
    }

    private IEnumerable<ValidationFinding> CheckProfiles(
        string relPath,
        IReadOnlyDictionary<string, object?> rawMap,
        Frontmatter fm)
    {
        foreach (var profile in _profiles)
        {
            if (profile.AllowedTypes.Count > 0 && !profile.AllowedTypes.Contains(fm.Type!))
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W202",
                    $"type '{fm.Type}' is not in profile '{profile.Name}' allowed_types");
            }

            foreach (var requiredKey in profile.RequiredExtensionKeys)
            {
                if (!rawMap.TryGetValue(requiredKey, out var value)
                    || value is null
                    || (value is string s && string.IsNullOrWhiteSpace(s)))
                {
                    yield return new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W201",
                        $"missing required profile '{profile.Name}' extension key '{requiredKey}'");
                }
            }
        }
    }

    private sealed record RawFrontmatterParseResult(
        bool Succeeded,
        IReadOnlyDictionary<string, object?>? RawMap,
        IReadOnlyList<ValidationFinding> Findings);

    private RawFrontmatterParseResult ParseFrontmatterRaw(
        string relPath,
        string text,
        MarkdownDocument ast)
    {
        if (ast.Count == 0 || ast[0] is not YamlFrontMatterBlock fmBlock)
        {
            if (StartsWithFrontmatterFence(text))
            {
                return new RawFrontmatterParseResult(
                    false,
                    null,
                    [
                        new ValidationFinding(
                            relPath,
                            1,
                            ValidationSeverity.Error,
                            "E002",
                            "frontmatter does not parse as a YAML mapping: the closing --- line is missing (section 4)")
                    ]);
            }

            return new RawFrontmatterParseResult(true, null, []);
        }

        var yaml = fmBlock.Lines.ToString();
        if (string.IsNullOrWhiteSpace(yaml))
        {
            return new RawFrontmatterParseResult(true, new Dictionary<string, object?>(StringComparer.Ordinal), []);
        }

        try
        {
            var rawMap = YamlSerializer.Deserialize<Dictionary<string, object?>>(yaml, _yamlOptions)
                ?? new Dictionary<string, object?>(StringComparer.Ordinal);
            return new RawFrontmatterParseResult(true, rawMap, []);
        }
        catch (YamlException ex) when (ex.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase))
        {
            return new RawFrontmatterParseResult(
                false,
                null,
                [
                    new ValidationFinding(
                        relPath,
                        ex.Start.Line > 0 ? ex.Start.Line + 1 : 1,
                        ValidationSeverity.Error,
                        "E007",
                        $"frontmatter repeats a key; keys must be unique (section 4): {ex.Message}")
                ]);
        }
        catch (YamlException ex)
        {
            return new RawFrontmatterParseResult(
                false,
                null,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Error,
                        "E002",
                        $"frontmatter does not parse as a YAML mapping: {ex.Message} (section 4)")
                ]);
        }
    }

    private static bool StartsWithFrontmatterFence(string text)
    {
        var firstNl = text.IndexOf('\n');
        var firstLine = (firstNl < 0 ? text : text[..firstNl]).TrimEnd('\r');
        return firstLine == "---";
    }

    private static IEnumerable<ValidationFinding> CheckStringFields(
        string relPath,
        IReadOnlyDictionary<string, object?> rawMap)
    {
        foreach (var key in new[] { "type", "title", "description", "status" })
        {
            if (rawMap.TryGetValue(key, out var val) && val is not null and not string)
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W117",
                    $"quote {key}: it parses as {val.GetType().Name}, not a string (section 4)");
            }
        }
    }

    private static IEnumerable<ValidationFinding> CheckTagsShape(
        string relPath,
        IReadOnlyDictionary<string, object?> rawMap)
    {
        if (!rawMap.TryGetValue("tags", out var tagsObj) || tagsObj is null)
        {
            yield break;
        }

        if (tagsObj is string s && !string.IsNullOrWhiteSpace(s))
        {
            var hint = s.Contains(',') ? $"; consumers read it as the single tag '{s}'" : string.Empty;
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W110",
                $"write tags as a YAML list (sections 4.1 and 11.2){hint}");
        }
        else if (tagsObj is not System.Collections.IList && tagsObj is not string)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W110",
                "write tags as a YAML list of strings (section 4.1)");
        }
    }

    private static IEnumerable<ValidationFinding> CheckLifecycle(
        BundleContent bundle,
        string relPath,
        Frontmatter fm,
        bool allowRootFallback)
    {
        if (!string.IsNullOrWhiteSpace(fm.Status)
            && fm.Status is not ("draft" or "stable" or "deprecated"))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W105",
                $"status is draft, stable, or deprecated; consumers treat '{fm.Status}' as not current (section 5.4)");
        }

        if (string.IsNullOrWhiteSpace(fm.SupersededBy))
        {
            yield break;
        }

        if (!string.Equals(fm.Status, "deprecated", StringComparison.Ordinal))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W123",
                "superseded_by has a meaning only with status: deprecated (section 5.4)");
        }

        foreach (var f in CheckPathField(bundle, relPath, "superseded_by", fm.SupersededBy, allowRootFallback))
        {
            yield return f;
        }
    }

    private static (DateTimeOffset? GeneratedAt, IReadOnlyList<ValidationFinding> Findings) CheckGenerated(
        string relPath,
        IReadOnlyDictionary<string, object?> rawMap,
        Frontmatter fm)
    {
        if (!rawMap.TryGetValue("generated", out var genObj) || genObj is null)
        {
            return (null, []);
        }

        if (fm.Generated is null || string.IsNullOrWhiteSpace(fm.Generated.By))
        {
            return (
                null,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W102",
                        "generated is a mapping with a by field (section 5.2)")
                ]);
        }

        var actorFindings = CheckActor(relPath, "generated.by", fm.Generated.By);
        if (string.IsNullOrWhiteSpace(fm.Generated.At))
        {
            return (null, actorFindings.ToArray());
        }

        var (moment, tsFindings) = CheckTimestamp(relPath, "generated.at", fm.Generated.At, warnDateOnly: true);
        return (moment, actorFindings.Concat(tsFindings).ToArray());
    }

    private static IEnumerable<ValidationFinding> CheckVerified(
        string relPath,
        Frontmatter fm,
        DateTimeOffset? generatedAt)
    {
        if (fm.Verified is null || fm.Verified.Count == 0)
        {
            yield break;
        }

        var validMoments = new List<DateTimeOffset>();
        for (var i = 0; i < fm.Verified.Count; i++)
        {
            var ev = fm.Verified[i];
            var field = $"verified[{i}]";
            if (string.IsNullOrWhiteSpace(ev.By) || string.IsNullOrWhiteSpace(ev.At))
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W104",
                    $"{field} needs by and at; consumers ignore it (section 5.2)");
                continue;
            }

            foreach (var f in CheckActor(relPath, $"{field}.by", ev.By))
            {
                yield return f;
            }

            var (moment, tsFindings) = CheckTimestamp(relPath, $"{field}.at", ev.At, warnDateOnly: true);
            foreach (var f in tsFindings)
            {
                yield return f;
            }

            if (moment is not null)
            {
                validMoments.Add(moment.Value);
            }
        }

        if (validMoments.Count > 0 && generatedAt is not null && validMoments.All(t => t < generatedAt.Value))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Info,
                "I204",
                "no verification is current: each verified event is older than generated.at, so consumers read the concept as unverified (section 5.3)");
        }
    }

    private static (HashSet<string> SourceIds, IReadOnlyList<ValidationFinding> Findings) CheckSources(
        BundleContent bundle,
        string relPath,
        Frontmatter fm,
        bool allowRootFallback)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var findings = new List<ValidationFinding>();

        if (fm.UsageWindow is not null)
        {
            findings.AddRange(CheckWindow(relPath, "usage_window", fm.UsageWindow));
        }

        if (fm.Sources is null)
        {
            return (ids, findings);
        }

        for (var i = 0; i < fm.Sources.Count; i++)
        {
            var entry = fm.Sources[i];
            var field = $"sources[{i}]";
            if (string.IsNullOrWhiteSpace(entry.Resource))
            {
                findings.Add(new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W106",
                    $"{field} needs a resource; consumers ignore it (section 5.1)"));
                continue;
            }

            if (!string.IsNullOrWhiteSpace(entry.Id) && !ids.Add(entry.Id))
            {
                findings.Add(new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W107",
                    $"{field}.id '{entry.Id}' is not unique (section 5.1)"));
            }

            if (!string.IsNullOrWhiteSpace(entry.Author))
            {
                findings.AddRange(CheckActor(relPath, $"{field}.author", entry.Author));
            }

            if (!string.IsNullOrWhiteSpace(entry.LastModified))
            {
                findings.AddRange(CheckTimestamp(relPath, $"{field}.last_modified", entry.LastModified, warnDateOnly: false).Findings);
            }

            if (entry.UsageWindow is not null)
            {
                findings.AddRange(CheckWindow(relPath, $"{field}.usage_window", entry.UsageWindow));
            }

            if (entry.UsageCount is not null && fm.UsageWindow is null && entry.UsageWindow is null)
            {
                findings.Add(new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W109",
                    $"{field}.usage_count needs a usage_window that gives its period (section 5.1)"));
            }

            if (!entry.Resource.Any(char.IsWhiteSpace))
            {
                findings.AddRange(CheckPathField(bundle, relPath, $"{field}.resource", entry.Resource, allowRootFallback));
            }
        }

        return (ids, findings);
    }

    private static IEnumerable<ValidationFinding> CheckWindow(
        string relPath,
        string field,
        UsageWindow window)
    {
        if (string.IsNullOrWhiteSpace(window.From) || string.IsNullOrWhiteSpace(window.To))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W101",
                $"{field} is a {{ from, to }} mapping of timestamps (section 5.1)");
            yield break;
        }

        foreach (var f in CheckTimestamp(relPath, $"{field}.from", window.From, warnDateOnly: false).Findings)
        {
            yield return f;
        }

        foreach (var f in CheckTimestamp(relPath, $"{field}.to", window.To, warnDateOnly: false).Findings)
        {
            yield return f;
        }
    }

    private static IEnumerable<ValidationFinding> CheckStaleAfter(
        string relPath,
        Frontmatter fm,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(fm.StaleAfter))
        {
            yield break;
        }

        var moment = ConceptTimestamp.ParseOrNull(fm.StaleAfter);
        if (moment is null)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W101",
                $"stale_after does not parse, so consumers never treat the concept as fresh (section 5.5); found '{fm.StaleAfter}'");
        }
        else if (now >= moment.Value)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Info,
                "I201",
                $"the concept is stale: stale_after {fm.StaleAfter} has passed (section 5.5)");
        }
    }

    private static IEnumerable<ValidationFinding> CheckComputation(
        BundleContent bundle,
        string relPath,
        IReadOnlyDictionary<string, object?> rawMap,
        Frontmatter fm,
        MarkdownDocument ast,
        bool allowRootFallback)
    {
        if (string.IsNullOrWhiteSpace(fm.Runtime))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W111",
                "an Attested Computation needs runtime (section 10.2)");
        }

        var fenceCount = CountComputationFences(ast);
        if (!string.IsNullOrWhiteSpace(fm.Computation))
        {
            foreach (var f in CheckPathField(bundle, relPath, "computation", fm.Computation, allowRootFallback))
            {
                yield return f;
            }

            if (fenceCount > 0)
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W112",
                    "with a computation field, do not also put a fenced block in the Computation section (section 10.3)");
            }
        }
        else if (fenceCount == 0)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W112",
                "no computation: no computation field and no fenced block in a Computation section, so the concept is not attestable (section 10.3)");
        }
        else if (fenceCount > 1)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W126",
                $"put exactly one fenced block in the Computation section; consumers use the first of {fenceCount} (section 10.3)");
        }

        if (fm.Parameters is not null)
        {
            for (var i = 0; i < fm.Parameters.Count; i++)
            {
                var p = fm.Parameters[i];
                if (string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.Type))
                {
                    yield return new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W113",
                        $"parameters[{i}] needs name and type (section 10.2)");
                }
            }
        }

        if (rawMap.ContainsKey("executor") && fm.Executor is not null)
        {
            if (string.IsNullOrWhiteSpace(fm.Executor.Resource))
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W114",
                    "executor is a mapping with a resource field (section 10.2)");
            }
            else
            {
                if (fm.Executor.Receipt is null)
                {
                    yield return new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W114",
                        "executor.receipt lists the fields that a run returns (section 10.2)");
                }

                foreach (var f in CheckPathField(bundle, relPath, "executor.resource", fm.Executor.Resource, allowRootFallback))
                {
                    yield return f;
                }
            }
        }

        if (rawMap.TryGetValue("attester", out var attesterRaw) && attesterRaw is not null)
        {
            if (fm.Attester is null || string.IsNullOrWhiteSpace(fm.Attester.Resource))
            {
                yield return new ValidationFinding(
                    relPath,
                    1,
                    ValidationSeverity.Warning,
                    "W114",
                    "attester is a mapping with a resource field (section 10.2)");
            }
            else
            {
                foreach (var f in CheckPathField(bundle, relPath, "attester.resource", fm.Attester.Resource, allowRootFallback))
                {
                    yield return f;
                }
            }
        }
        else
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Info,
                "I205",
                "without an attester, consumers cannot show values from this computation as attested (section 10.2)");
        }
    }

    private static int CountComputationFences(MarkdownDocument ast)
    {
        int? level = null;
        var count = 0;
        foreach (var block in ast)
        {
            if (block is HeadingBlock heading)
            {
                var text = ConceptDocument.ExtractInlinePlainText(heading.Inline);
                if (level is not null && heading.Level <= level.Value)
                {
                    break;
                }

                if (level is null && string.Equals(text, "Computation", StringComparison.OrdinalIgnoreCase))
                {
                    level = heading.Level;
                }

                continue;
            }

            if (level is not null && block is FencedCodeBlock)
            {
                count++;
            }
        }

        return count;
    }

    private static IEnumerable<ValidationFinding> CheckBodyLinksAndFootnotes(
        BundleContent bundle,
        string relPath,
        MarkdownDocument ast,
        IReadOnlySet<string> sourceIds,
        bool allowRootFallback)
    {
        var reportedFootnotes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in ast.Descendants())
        {
            switch (node)
            {
                case FootnoteLink { IsBackLink: false } fn:
                {
                    var rawLabel = fn.Footnote?.Label;
                    if (string.IsNullOrWhiteSpace(rawLabel))
                    {
                        break;
                    }

                    var label = rawLabel.StartsWith('^') ? rawLabel[1..] : rawLabel;
                    if (!sourceIds.Contains(label) && reportedFootnotes.Add(label))
                    {
                        yield return new ValidationFinding(
                            relPath,
                            fn.Line + 1,
                            ValidationSeverity.Warning,
                            "W108",
                            $"footnote [^{label}] has no sources entry with that id (section 5.1)");
                    }

                    break;
                }

                case LinkInline link when !link.IsImage && !string.IsNullOrWhiteSpace(link.Url):
                {
                    if (link.Url.StartsWith('#'))
                    {
                        break;
                    }

                    if (BundlePathResolver.ResolveInBundle(bundle, relPath, link.Url, isPathField: false, allowRootFallback).Kind == PathResolutionKind.Missing)
                    {
                        yield return new ValidationFinding(
                            relPath,
                            link.Line + 1,
                            ValidationSeverity.Warning,
                            "W115",
                            $"link target '{link.Url}' is not in the bundle (section 6.1)");
                    }

                    break;
                }
            }
        }
    }

    private static IEnumerable<ValidationFinding> CheckActor(
        string relPath,
        string field,
        string value)
    {
        if (!Actor.TryParse(value, out _))
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W103",
                $"{field} is an actor: <producer>/<version> or <scheme>:<id>, such as human:<id> (section 7); found '{value}'");
        }
    }

    private static (DateTimeOffset? Instant, IReadOnlyList<ValidationFinding> Findings) CheckTimestamp(
        string relPath,
        string field,
        string value,
        bool warnDateOnly)
    {
        var form = ConceptTimestamp.TryParse(value, out var instant);
        if (form is TimestampForm.Invalid or TimestampForm.None)
        {
            return (
                null,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W101",
                        $"{field} is an RFC 3339 date-time with an offset, such as 2026-06-30T14:00:00Z, or a date such as 2026-06-30 (section 5); found '{value}'")
                ]);
        }

        if (warnDateOnly && form == TimestampForm.DateOnly)
        {
            return (
                instant,
                [
                    new ValidationFinding(
                        relPath,
                        1,
                        ValidationSeverity.Warning,
                        "W122",
                        $"write {field} as a date-time, because consumers compare it with verified[].at / generated.at (section 5)")
                ]);
        }

        return (instant, []);
    }

    private static IEnumerable<ValidationFinding> CheckPathField(
        BundleContent bundle,
        string relPath,
        string field,
        string value,
        bool allowRootFallback)
    {
        var resolution = BundlePathResolver.ResolveInBundle(bundle, relPath, value, isPathField: true, allowRootFallback);
        if (resolution.Kind == PathResolutionKind.Missing)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W116",
                $"{field} '{value}' does not resolve to a file in the bundle (section 6.2)");
        }
        else if (resolution.Kind == PathResolutionKind.FallbackRoot)
        {
            yield return new ValidationFinding(
                relPath,
                1,
                ValidationSeverity.Warning,
                "W119",
                $"{field} '{value}' resolves only from the bundle root, through the v0.2 fallback; write it as /{value} (section 6.2)");
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9.+-]+(\s+(OR|AND|WITH)\s+[A-Za-z0-9.+-]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex CreateSpdxRegex();
}
