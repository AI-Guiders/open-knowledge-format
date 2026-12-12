# OpenKnowledgeFormat

MIT-licensed .NET library for reading, writing, scanning, and validating [Open Knowledge Format (OKF) v0.3](https://github.com/open-knowledge-format/open-knowledge-format/blob/main/SPEC.md) Markdown bundles.

```markdown
---
type: Metric
title: Monthly Recurring Revenue
status: stable
tags: [finance, revenue]
generated: { by: agent/model, at: "2026-06-20T14:00:00Z" }
verified: { by: "human:alice", at: "2026-06-25T09:00:00Z" }
stale_after: "2026-12-31T00:00:00Z"
x-owner: team-fin
---

# Monthly Recurring Revenue

Sum of active subscription revenue normalized to a 30-day month.
```

## What you get

- Lossless read and write of OKF Markdown concepts with [spec-compliant](https://github.com/open-knowledge-format/open-knowledge-format/blob/main/SPEC.md) core fields.
- Preservation of formatting, line endings, and custom frontmatter extensions across round-trips.
- Trust-tier and freshness evaluation from verification and staleness metadata.
- Structured projections from any concept: heading outline, summary preview, links, citations, and computation metadata.
- Bundle scanner and conformance validator for both on-disk folders and in-memory bundles.
- Dependency injection via `AddOpenKnowledgeFormat()` with selectable Markdown flavors and custom profiles.

## Quick start

```csharp
using Microsoft.Extensions.DependencyInjection;
using OpenKnowledgeFormat;

var services = new ServiceCollection();
services.AddOpenKnowledgeFormat(okf => okf
    .UseGfm()
    .UseProfile<MyOrgProfile>());

using var provider = services.BuildServiceProvider();

var reader = provider.GetRequiredService<IConceptFormatReader>();
var doc = reader.Read(File.ReadAllText("metrics/mrr.md"));

var trust = doc.GetTrustTier();
var freshness = doc.GetFreshness();
var outline = doc.ExtractOutline();

var updated = doc.WithProfile(new MyOrgProfile { Owner = "finance" });
var markdown = reader.Write(updated);

var validator = provider.GetRequiredService<IBundleValidator>();
var result = validator.Validate("path/to/bundle");
```

## Problem

- Splitting Markdown frontmatter by `---` strings breaks YAML edge cases, loses formatting on write, or drops custom keys.
- Every tool ends up re-implementing OKF rules for verification trust, staleness, bundle-relative links, and `index.md` / `log.md` checks.

## Solution

- One vendor-neutral package implementing OKF v0.3 with immutable models, lossless extension preservation, and DI.

## When not to use

- You only need a Markdown-to-HTML renderer or generic YAML serializer with no OKF bundle semantics.
- You need domain-specific knowledge-base policies — layer those on top in a profile package.

## License

MIT — see [LICENSE](LICENSE).
