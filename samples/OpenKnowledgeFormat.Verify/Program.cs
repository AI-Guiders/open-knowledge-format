using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using OpenKnowledgeFormat;

var services = new ServiceCollection();
services.AddOpenKnowledgeFormat();
using var sp = services.BuildServiceProvider();

var reader = sp.GetRequiredService<IConceptFormatReader>();
var validator = sp.GetRequiredService<IBundleValidator>();
var scanner = sp.GetRequiredService<IBundleScanner>();

Console.WriteLine("=== 1. Immutable Model, Round-trip (LF & CRLF), Extensions & In-Memory Conformance ===");

var richConcept =
    "---\n" +
    "type: Attested Computation\n" +
    "title: Revenue for fiscal year\n" +
    "description: Recognized revenue.\n" +
    "tags: \"finance, revenue\"\n" +
    "status: stable\n" +
    "runtime: bigquery\n" +
    "parameters:\n" +
    "  name: year\n" +
    "  type: integer\n" +
    "  required: true\n" +
    "executor:\n" +
    "  resource: /references/skills/run-on-bq.md\n" +
    "  receipt: [job_id, executed_sql, result]\n" +
    "attester:\n" +
    "  resource: /references/attesters/sql-equality.py\n" +
    "generated: { by: reference_agent/gemini-2.5-pro, at: \"2026-06-20T14:00:00Z\" }\n" +
    "verified: { by: \"human:ahormati\", at: \"2026-06-25T09:00:00Z\" }\n" +
    "stale_after: \"2026-12-31T00:00:00Z\"\n" +
    "sources:\n" +
    "  id: rev-policy\n" +
    "  resource: https://wiki.acme/finance/revenue-recognition\n" +
    "  title: Revenue recognition policy\n" +
    "x-acme-owner: team-fin\n" +
    "project: open-knowledge-format\n" +
    "scope: door-to-singularity\n" +
    "---\n\n" +
    "# Computation\n\n" +
    "```sql\n" +
    "SELECT SUM(amount) AS revenue FROM t WHERE y = @year\n" +
    "```\n\n" +
    "| Col | Type |\n" +
    "| :--- | ---: |\n" +
    "| `amount` | NUMERIC |\n\n" +
    "- [x] Approved\n" +
    "- [ ] Archived\n\n" +
    "See https://example.com and [policy](../metrics/income.md)[^rev-policy].\n\n" +
    "[^rev-policy]: Revenue recognition policy\n";

var doc = reader.Read(richConcept, ConceptId.Parse("computations/revenue"));
var untouched = reader.Write(doc);
Console.WriteLine($"Untouched LF roundtrip exact ==: {untouched == richConcept}");

var crlf = "---\r\ntype: Note\r\n---\r\n\r\n# Heading\r\n\r\nHello.\r\n";
var crlfOut = reader.Write(reader.Read(crlf));
Console.WriteLine($"CRLF content preserved (LF-normalized): {crlfOut.Replace("\r\n", "\n") == crlf.Replace("\r\n", "\n")}");

Console.WriteLine($"Tags count (expect 1 scalar 'finance, revenue'): {doc.Frontmatter!.Tags!.Count} -> [{string.Join(" | ", doc.Frontmatter.Tags)}]");
Console.WriteLine($"Verified count (expect 1 from bare mapping): {doc.Frontmatter.Verified!.Count}");
Console.WriteLine($"Sources count (expect 1 from bare mapping): {doc.Frontmatter.Sources!.Count}");
Console.WriteLine($"Parameters count (expect 1 from bare mapping): {doc.Frontmatter.Parameters!.Count}");
Console.WriteLine($"TrustTier: {doc.GetTrustTier()}, Lifecycle: {doc.GetLifecycleStatus()}, Freshness(@2026-07-01): {doc.GetFreshness(new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero))}, Freshness(@2027-01-01): {doc.GetFreshness(new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero))}");

var comp = doc.ExtractComputation();
Console.WriteLine($"Computation: Runtime={comp?.Runtime}, IsAttestable={comp?.IsAttestable}, Lang={comp?.InlineLanguage}, Params={comp?.Parameters.Count}");
var outline = doc.ExtractOutline();
var preview = doc.ExtractPreview();
var links = doc.ExtractLinks();
Console.WriteLine($"Outline sections: {outline.Sections.Count}, Preview(fromDesc={preview.FromDescription}): '{preview.Summary}'");
Console.WriteLine($"Links: {links.Targets.Count}, Footnotes: [{string.Join(", ", links.FootnoteCitations)}]");

var ext = doc.GetProfile<DemoProfile>();
Console.WriteLine($"Extension profile: Project={ext?.Project}, Scope={ext?.Scope}");

var mutatedDoc = doc
    .WithProfile(new DemoProfile { Project = "okf-dotnet", Scope = "door-to-singularity" })
    .TransformFrontmatter(fm => fm with { Status = "draft" });
Console.WriteLine($"Original doc remained immutable (Status={doc.Frontmatter.Status}, Project={doc.GetProfile<DemoProfile>()?.Project})");

var mutated = reader.Write(mutatedDoc);
var reloaded = reader.Read(mutated, doc.Id);
Console.WriteLine($"Mutated reload: Status={reloaded.Frontmatter?.Status}, Project={reloaded.GetProfile<DemoProfile>()?.Project}, x-acme-owner={reloaded.Frontmatter?.GetExtensionValue("x-acme-owner")}");

var noFmDoc = reader.Read("# Plain Note\n\nJust text.\n");
var withFmDoc = noFmDoc.WithFrontmatter(new Frontmatter { Type = "Note", Title = "Plain Note" });
var withFm = reader.Write(withFmDoc);
Console.WriteLine($"Added frontmatter blank line preserved: {withFm.Contains("---\n\n# Plain Note", StringComparison.Ordinal)}, reload type: {reader.Read(withFm).Frontmatter?.Type}");

var idxText = BundleIndex.Render(
    [new BundleIndexSection("Concepts", [new BundleIndexEntry("Note", "note.md", "A note.")])],
    isBundleRoot: true,
    existingRootIndexText: "---\nokf_version: \"0.3\"\ntitle: Custom\nx-keep: true\n---\n\n# Old\n");
var parsedIdx = BundleIndex.Parse(idxText, isBundleRoot: true);
Console.WriteLine($"BundleIndex preserved title={parsedIdx.Metadata?.Title}, x-keep={parsedIdx.Metadata?.Extensions?["x-keep"]}, entries={parsedIdx.Sections[0].Entries.Count}");

Console.WriteLine("\n=== 2. Pure In-Memory Bundle Conformance (Zero IO) & Disk Verification ===");
var memoryBundle = new BundleContent(
    "mem://okf-bundle",
    [
        new BundleFile("index.md", "---\nokf_version: \"0.3\"\ntitle: Memory Bundle\nlicense: MIT\n---\n\n# Metrics\n\n* [Income](metrics/income.md) - Income.\n"),
        new BundleFile("metrics/income.md", "---\ntype: Metric\ntitle: Income\nstatus: stable\ngenerated: { by: ref/1.0, at: \"2026-06-20T22:53:05Z\" }\nverified: { by: \"human:dmitry\", at: \"2026-06-21T01:00:00Z\" }\n---\n\nSee [revenue](../computations/revenue.md).\n"),
        new BundleFile("computations/revenue.md", richConcept),
        new BundleFile("log.md", "# Log\n\n## 2026-06-25\n* **Update**: Verified revenue.\n"),
    ],
    knownFilePaths: new HashSet<string>(
    [
        "index.md",
        "metrics/income.md",
        "computations/revenue.md",
        "log.md",
        "references/skills/run-on-bq.md",
        "references/attesters/sql-equality.py",
    ], StringComparer.OrdinalIgnoreCase));

var memVal = validator.Validate(memoryBundle, new BundleValidationOptions { Now = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero) });
var memScan = scanner.Scan(memoryBundle, new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero));
Console.WriteLine($"In-memory bundle: files={memVal.FilesChecked}, concepts={memVal.ConceptCount}, errors={memVal.ErrorCount}, warnings={memVal.WarningCount}, scanned={memScan.Concepts.Count}");

var tempBundle = Path.Combine(Path.GetTempPath(), "okf-verify-" + Guid.NewGuid().ToString("N")[..8]);
Directory.CreateDirectory(Path.Combine(tempBundle, "computations"));
Directory.CreateDirectory(Path.Combine(tempBundle, "metrics"));
Directory.CreateDirectory(Path.Combine(tempBundle, "references", "skills"));
Directory.CreateDirectory(Path.Combine(tempBundle, "references", "attesters"));
try
{
    File.WriteAllText(Path.Combine(tempBundle, "index.md"),
        "---\nokf_version: \"0.3\"\ntitle: Acme finance\nlicense: CC-BY-4.0\n---\n\n# Metrics\n\n* [Income](metrics/income.md) - Income metrics.\n");
    File.WriteAllText(Path.Combine(tempBundle, "references", "skills", "run-on-bq.md"), "Run SQL.");
    File.WriteAllText(Path.Combine(tempBundle, "references", "attesters", "sql-equality.py"), "assert True");
    File.WriteAllText(Path.Combine(tempBundle, "metrics", "income.md"),
        "---\ntype: Metric\ntitle: Income\nstatus: stable\ngenerated: { by: ref/1.0, at: \"2026-06-20T22:53:05Z\" }\nverified: { by: \"process:nightly\", at: \"2026-06-21T01:00:00Z\" }\n---\n\nSee [revenue](../computations/revenue.md).\n");
    File.WriteAllText(Path.Combine(tempBundle, "computations", "revenue.md"), richConcept);
    File.WriteAllText(Path.Combine(tempBundle, "log.md"),
        "# Log\n\n## 2026-06-25\n* **Update**: Verified revenue.\n\n## 2026-06-20\n* **Creation**: Initial.\n");

    var cleanRes = validator.Validate(tempBundle, new BundleValidationOptions { Now = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero) });
    Console.WriteLine($"Clean disk bundle: files={cleanRes.FilesChecked}, concepts={cleanRes.ConceptCount}, errors={cleanRes.ErrorCount}, warnings={cleanRes.WarningCount}, info={cleanRes.InfoCount}");

    var profileYamlPath = Path.Combine(tempBundle, ".okf-profile.yaml");
    File.WriteAllText(profileYamlPath,
        "name: demo\nmarkdown_flavor: gfm\nextension_keys: [project, scope]\nrequired_extension_keys: [project]\nallowed_types: [Metric, Attested Computation]\n");
    var profServices = new ServiceCollection();
    profServices.AddOpenKnowledgeFormat(okf => okf
        .UseOkfStandard()
        .UseProfile<DemoProfile>()
        .UseProfileFromFile(profileYamlPath));
    using var profSp = profServices.BuildServiceProvider();
    var profValidator = profSp.GetRequiredService<IBundleValidator>();
    var profRes = profValidator.Validate(tempBundle, new BundleValidationOptions { Now = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero) });
    Console.WriteLine($"Profile validation: flavor={profSp.GetRequiredService<MarkdownFlavor>().Name}, info={profRes.InfoCount}, W201={profRes.Findings.Count(f => f.Code == "W201")}");

    File.WriteAllText(Path.Combine(tempBundle, "metrics", "index.md"), "---\ntitle: illegal\n---\n\n# Metrics\n");
    File.WriteAllText(Path.Combine(tempBundle, "log.md"), "---\ntype: Log\n---\n\n## not-a-date\n* Bad\n");
    File.WriteAllText(Path.Combine(tempBundle, "broken.md"), "---\ntype: Note\ntype: Duplicate\nstale_after: not-a-date\n---\n\nBody\n");
    var brokenRes = validator.Validate(tempBundle);
    Console.WriteLine($"Injected errors bundle: conformant={brokenRes.IsConformant}, errors={brokenRes.ErrorCount}, warnings={brokenRes.WarningCount}");
    Console.WriteLine($"Error codes: [{string.Join(", ", brokenRes.Findings.Where(f => f.Severity == ValidationSeverity.Error).Select(f => f.Code).Order())}]");
}
finally
{
    Directory.Delete(tempBundle, recursive: true);
}

var liveKnowledge = @"D:\Experiments\agent-notes\knowledge";
if (Directory.Exists(liveKnowledge))
{
    Console.WriteLine("\n=== 3. Live Corpus Validation & Scan (D:\\Experiments\\agent-notes\\knowledge) ===");
    var sw = Stopwatch.StartNew();
    var liveRes = validator.Validate(liveKnowledge);
    sw.Stop();
    Console.WriteLine($"Validated {liveRes.FilesChecked} files ({liveRes.ConceptCount} concepts) in {sw.ElapsedMilliseconds} ms | okf_version={liveRes.OkfVersion}");
    Console.WriteLine($"Result: conformant={liveRes.IsConformant} | Errors={liveRes.ErrorCount}, Warnings={liveRes.WarningCount}, Info={liveRes.InfoCount}");

    foreach (var grp in liveRes.Findings.GroupBy(f => (f.Severity, f.Code)).OrderBy(g => g.Key.Severity).ThenBy(g => g.Key.Code))
    {
        Console.WriteLine($"  {grp.Key.Severity,-7} {grp.Key.Code}: {grp.Count()} (e.g. {grp.First().RelativePath}: {grp.First().Message})");
    }

    var swScan = Stopwatch.StartNew();
    var liveScan = scanner.Scan(liveKnowledge);
    swScan.Stop();
    Console.WriteLine($"Scanned {liveScan.Concepts.Count} concepts ({liveScan.SkippedFiles.Count} non-concepts) in {swScan.ElapsedMilliseconds} ms");
    Console.WriteLine($"Trust breakdown: HumanReviewed={liveScan.Concepts.Count(c => c.TrustTier == TrustTier.HumanReviewed)}, MachineConfirmed={liveScan.Concepts.Count(c => c.TrustTier == TrustTier.MachineConfirmed)}, Unverified={liveScan.Concepts.Count(c => c.TrustTier == TrustTier.Unverified)}");
}

public sealed record DemoProfile
{
    public string? Project { get; init; }
    public string? Scope { get; init; }
}
