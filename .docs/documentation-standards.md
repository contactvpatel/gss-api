# Documentation Standards

[← Back to README](README.md)

## Table of Contents

- [Overview](#overview)
- [Organization](#organization)
- [Document Template](#document-template)
- [Content Guidelines](#content-guidelines)
- [Cross-References and Duplication](#cross-references-and-duplication)
- [Microsoft and Industry Alignment](#microsoft-and-industry-alignment)
- [Checklist for New or Updated Docs](#checklist-for-new-or-updated-docs)
- [References](#references)

---

## Overview

This document defines the repository's enforceable documentation contract. Consistent structure matters, but implementation accuracy is the priority: current-behavior claims must be supportable from the GSS source, tests, configuration, or scripts.

## Organization

Documentation is split by **purpose**, not by feature:

| Folder | Purpose | Audience | Example |
|--------|---------|----------|---------|
| **`/standards`** | Mandatory rules for how we write code. Must-follow. | All developers | Naming, API response format, cancellation tokens |
| **`/architecture`** | Design decisions and cross-cutting concerns. Explains *why*. | Architects, senior devs | Exception handling, Dapper approach, health checks |
| **`/guides`** | How-to and implementation steps. Explains *how*. | Developers implementing features | DbUp migrations, HttpClient factory, Mapster |
| **`/features`** | One business feature each: data, endpoints, rules, scope. Explains *what*. | Developers, UI developers, QA | Survey types, questions, surveys |
| **`/testing`** | Testing strategy, coverage, and test patterns. | Developers, QA | Testing comprehensive guide, architecture testing guide |

- **Index**: [`.docs/README.md`](README.md) is the single entry point and must list every doc with a one-line description (the repository root `README.md` links into it).
- **One topic per doc**: Each file covers a single topic so readers know where to look.
- **Depth**: All topic folders are one level deep (`.docs/<folder>/<file>.md`). Do not nest further.

---

## Document Template

Every topic doc under `architecture/`, `features/`, `guides/`, `standards/`, or `testing/` MUST follow this structure:

```markdown
# Document Title

[← Back to README](path/to/README.md)

## Table of Contents

- [Section One](#section-one)
- [Section Two](#section-two)
- ...

---

## Overview

Brief purpose of the doc and what the reader will learn. One short paragraph is enough.

## Section One
...
```

### Rules

1. **Title**: The first line is one `#` heading matching the file topic (e.g. "API Response Formats Guide").
2. **Back link**: `[← Back to README](../README.md)` appears within the first five lines of a topic doc. Use `[← Back to README](README.md)` for a document at the `.docs/` root.
3. **Table of Contents**: A doc with four or more `##` sections MUST contain `## Table of Contents`. List all `##` headings; anchors are lowercase, spaces become hyphens, punctuation removed (e.g. `## Decision Matrix: What to Log` → `#decision-matrix-what-to-log`).
4. **Horizontal rule**: `---` between TOC and first section.
5. **Overview**: First section after TOC. One short paragraph stating purpose and scope.
6. **Sections**: Use `##` for main sections, `###` for subsections. Prefer consistent patterns (e.g. "Why X?", "What problem it solves", "How it works", "Implementation details", "Best practices", "Troubleshooting").
7. **Related docs**: The final `##` section MUST be `## Related Documentation` or `## References`. Link to other docs and authoritative external sources instead of duplicating them.

Short docs (e.g. a single diagram) may omit the TOC but must keep the Back link and a brief intro.

### Feature Doc Template

A doc under `features/` is named `<feature>-feature.md`, titled `# <Feature> Feature`, and has exactly these `##` sections in this order (`DocumentationTests.FeatureDocs_FollowTheFeatureTemplate`). Keep each one short; link to architecture docs instead of re-explaining shared behavior.

| Section | Content |
| --- | --- |
| `## Table of Contents` | Every `##` section. |
| `## Overview` | What the feature is, its base route, and which tables it writes and reads. Two or three sentences. |
| `## Data Model` | Tables in use (read or write, and why), a Mermaid relationship diagram, the columns that matter, the migrations that add them, and other features that read the tables. "None" when the feature stores nothing. |
| `## Endpoints` | One table: `Method and route`, `ASM permission`, `Success`, `Errors`. |
| `## Business Rules` | Request validation, the order of checks on a write, and per operation (create, update, delete, reads) each check with where it runs, what it queries and its status code. A large feature groups them under `###` subsections. |
| `## Authorization and Department Scoping` | Module code, and which departments or divisions the caller sees and changes. |
| `## Request and Response Examples` | One labeled illustrative request and response. |
| `## Code Map` | Table of files per layer (Core, Business, Infrastructure, Api). |
| `## Testing` | Unit, integration and architecture test classes. |
| `## Known Limits` | One bullet per gap, race or unconfirmed assumption. |
| `## References` | Related feature and architecture docs. |

---

## Content Guidelines

- **Detail**: Be specific enough that a new team member can follow the doc without guessing. Include:
  - When to use the feature or guideline
  - Concrete examples (code, config, or commands)
  - Configuration and troubleshooting where relevant
- **Clarity**: Use short sentences and bullet lists. Avoid long walls of text.
- **Accuracy**: Keep file paths, namespaces, and code samples in sync with the codebase. Prefer referencing the repo over pasting large blocks that can go stale.
- **Current versus illustrative**: A real repository path, command, endpoint, configuration key, service, or type is a current implementation claim and MUST exist. Fictional feature names are allowed only when the surrounding text explicitly labels the example as illustrative.
- **Measurements and status**: Do not publish performance numbers, coverage percentages, compliance labels, or "complete"/"production-ready" status without a reproducible command and current evidence. Describe a measurement method instead of inventing a result.
- **Time-sensitive behavior**: Examples under `src/` use the injected `TimeProvider`; do not teach direct wall-clock reads that architecture tests reject.
- **Tone**: Neutral and instructional. Use "MUST" / "SHOULD" / "MAY" in standards; "recommended" / "optional" in guides.

---

## Cross-References and Duplication

- **Single source of truth**: Define each concept in one place. Other docs should *link* to it, not re-explain it in full.
  - Example: The canonical API response shape is in `standards/api-response-formats.md`. `architecture/exception-handling.md` should describe how exceptions map to that format and link to the standards doc for the full schema.
- **Related Documentation**: Each doc should end with links to:
  - Other docs in this repo that extend or depend on the topic
  - Official Microsoft or industry references (see below)
- **Avoid**: Copy-pasting the same tables, JSON samples, or long explanations into multiple files. Use a link and a one-line summary instead.
- **Local links**: Every relative Markdown link MUST resolve from the containing file. Use repository-relative paths only as inline code, not as Markdown links from the wrong directory.

---

## Microsoft and Industry Alignment

Docs should align with:

- **Microsoft Learn**: Where applicable, cite [learn.microsoft.com](https://learn.microsoft.com) (e.g. naming, async, health checks, resilience). Prefer "aligns with" or "extends" rather than re-writing Microsoft’s content.
- **.NET guidelines**: Follow [.NET coding guidelines](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions) and project-specific conventions documented in `/standards`.
- **Industry**: For HTTP, security, and APIs, reference common standards (e.g. RFCs, OWASP, REST best practices) in a "References" section rather than duplicating them.
- **Explicit precedence**: Every file in `/standards` MUST say that the cited external specification or Microsoft's guidance **takes precedence** when it conflicts with repository prose. Repository-specific rules may be stricter when the external guidance permits a choice.

This keeps the doc set consistent with Microsoft and industry standards without duplicating external content.

### Verification checklist (per doc)

- **Standards** (`/standards`): State that [Microsoft’s guidance](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions) (or the cited standard) **takes precedence** when in conflict. Include a **References** section with at least one `learn.microsoft.com` link where applicable.
- **Architecture & guides**: Include a **References** or **Related Documentation** section that links to:
  - Microsoft Learn for ASP.NET Core / .NET topics (e.g. [learn.microsoft.com/aspnet/core](https://learn.microsoft.com/en-us/aspnet/core/)).
  - RFCs, OWASP, or W3C/MDN where relevant (HTTP, security, APIs).
- **URLs**: Prefer **learn.microsoft.com** over legacy **docs.microsoft.com** for Microsoft links.

---

## Checklist for New or Updated Docs

- [ ] Placed in the correct folder (standards / architecture / guides / testing).
- [ ] Listed in `.docs/README.md` with a one-line description.
- [ ] Uses the template: Title → Back to README → TOC (if 4+ sections) → `---` → Overview → sections.
- [ ] Overview is one short paragraph; no long intro before the Back link.
- [ ] All `##` sections appear in the TOC with correct anchors.
- [ ] The final `##` section is "Related Documentation" or "References" and includes authoritative links where relevant.
- [ ] No large duplication of content that already exists in another doc; use cross-links instead.
- [ ] Code/config examples and paths match the current codebase.
- [ ] Illustrative feature examples are labeled and cannot be mistaken for shipped GSS code.
- [ ] Measurements, coverage, compliance, and completion claims have reproducible current evidence.
- [ ] Every local Markdown link resolves from this file.

## References

- [Microsoft Writing Style Guide](https://learn.microsoft.com/en-us/style-guide/welcome/)
- [Microsoft .NET documentation](https://learn.microsoft.com/en-us/dotnet/)
