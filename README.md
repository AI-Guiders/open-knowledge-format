# OpenKnowledgeFormat

Vendor-neutral, MIT-licensed .NET library for the [Open Knowledge Format (OKF) v0.3](https://github.com/open-knowledge-format/open-knowledge-format).

## Features

- **Unified Markdown AST (`Markdig 1.6.0`):** Each `.md` document is parsed as a single `MarkdownDocument` whose leading `YamlFrontMatterBlock` lives in the same AST as headings, GFM pipe tables, task lists, autolinks, and `[^label]` footnotes, and writes back via `RoundtripRenderer`.
- **YAML 1.2 Core Schema (`SharpYaml 3.18.0`):** Enforces unique keys, preserves timestamps as strings without YAML 1.1 implicit conversion, and accepts single items for list fields (`tags`, `sources`, `verified`, `parameters`).
- **OKF v0.3 Domain Model:** `ConceptId`, `ConceptDocument`, `Frontmatter`, `SourceEntry`, `UsageWindow`, `GeneratedEvent`, `VerifiedEvent`, `TrustTier`, `LifecycleStatus`, `FreshnessState`, `Actor`, `BundleIndex`, `BundleLog`, and `Attested Computation` (`Runtime`, `Parameters`, `Executor`, `Attester`).
- **Lossless `Extensions`:** Unknown frontmatter keys are preserved in `Frontmatter.Extensions` across round-trips and can be accessed via typed `GetExtension<TProfile>()` / `SetExtension<TProfile>(...)`.
- **AST Projections:** `ExtractOutline()`, `ExtractPreview()`, `ExtractLinks()`, and `ExtractComputation()`.
- **Bundle Conformance & Scanning:** `IBundleValidator` (OKF v0.3 `E*`/`W*`/`I*` findings) and `IBundleScanner`.
- **Dependency Injection:** `services.AddOpenKnowledgeFormat()`.

## Quick Start

```csharp
using Microsoft.Extensions.DependencyInjection;
using OpenKnowledgeFormat;

var services = new ServiceCollection();
services.AddOpenKnowledgeFormat(okf => okf
    .UseGfm() // or UseOkfStandard(), UseCommonMark(), UseFlavor(...)
    .UseProfile<MyOrgProfile>()
    // .UseProfileFromFile("okf-profile.yaml")
);
using var provider = services.BuildServiceProvider();

var reader = provider.GetRequiredService<IConceptFormatReader>();
var doc = reader.Read(File.ReadAllText("metrics/income-statement.md"));

var trust = doc.GetTrustTier();
var freshness = doc.GetFreshness();
var outline = doc.ExtractOutline();
var profile = doc.GetProfile<MyOrgProfile>();

var validator = provider.GetRequiredService<IBundleValidator>();
var result = validator.Validate("path/to/bundle");
```

## License

MIT — see [LICENSE](LICENSE).
