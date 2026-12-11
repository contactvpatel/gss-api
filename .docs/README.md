# Documentation Index

All technical documentation for the GSS API, organized by purpose.

**Examples**: code samples in standards and guides may use an illustrative domain (`Member`, `Item`, `Assignment`, `Location`, `Category`, ...). Those types are not part of GSS; substitute your feature's entities. Paths, commands, configuration keys, measurements, and statements about current behavior must match the repository implementation.

**Standard**: every doc follows the [documentation standards](documentation-standards.md) — a common template, one topic per file, cross-links instead of duplication.

## Table of Contents

- [Quick Start](#quick-start)
- [Folder Map](#folder-map)
- [Standards](#-standards)
- [Architecture](#-architecture)
- [Guides](#-guides)
- [Features](#-features)
- [Testing](#-testing)
- [Conventions for This Index](#conventions-for-this-index)

---

## Quick Start

| I want to… | Start here |
| --- | --- |
| Set up secrets for local development | [guides/local-secrets.md](guides/local-secrets.md) |
| Run everything in containers | [guides/docker-compose.md](guides/docker-compose.md) |
| Understand the project layout | [architecture/project-structure.md](architecture/project-structure.md) |
| Follow the API response contract | [standards/api-response-formats.md](standards/api-response-formats.md) |
| Add a database migration | [guides/dbup-migrations.md](guides/dbup-migrations.md) |
| Call an external HTTP service | [guides/httpclient-factory.md](guides/httpclient-factory.md) |
| Add caching to a service | [guides/hybrid-caching.md](guides/hybrid-caching.md) |
| Write tests | [testing/testing-comprehensive-guide.md](testing/testing-comprehensive-guide.md) |
| Change middleware, CORS or rate limits | [architecture/api-pipeline.md](architecture/api-pipeline.md) |
| Understand exception flow | [architecture/exception-handling.md](architecture/exception-handling.md) |
| Look up a feature's endpoints and rules | [Features](#-features) |
| Tune performance | [guides/performance-optimization-guide.md](guides/performance-optimization-guide.md) |

---

## Folder Map

| Folder | Purpose | Audience |
| --- | --- | --- |
| [`standards/`](#-standards) | Mandatory rules for how we write code. MUST follow. | All developers |
| [`architecture/`](#-architecture) | Design decisions and cross-cutting concerns. Explains *why*. | Architects, senior devs |
| [`guides/`](#-guides) | How-to implementation steps. Explains *how*. | Developers implementing features |
| [`features/`](#-features) | One business feature each: data, endpoints, rules, scope. Explains *what*. | Developers, UI developers, QA |
| [`testing/`](#-testing) | Testing strategy, coverage, and test patterns. | Developers, QA |

All folders are one level deep. Do not nest further. See [documentation-standards.md](documentation-standards.md) for the document template.

---

## 📂 Standards

**Mandatory guidelines that define how we write code. These ensure consistency, maintainability, and quality across the codebase.**

| Doc | Purpose |
| --- | --- |
| [api-response-formats.md](standards/api-response-formats.md) | Standard JSON shape (`Succeeded`, `Message`, `Data`, `Errors`) for every endpoint. |
| [api-versioning-guidelines.md](standards/api-versioning-guidelines.md) | URL-segment versioning (`api/v{version}`), `api-version` header, deprecation and sunset headers. |
| [cancellation-token-guidelines.md](standards/cancellation-token-guidelines.md) | Mandatory `CancellationToken` usage on async methods. |
| [collection-types-guidelines.md](standards/collection-types-guidelines.md) | Collection types per layer: `IReadOnlyList<T>` returns and batch parameters, `ImmutableArray<T>` cache values, `FrozenDictionary` lookups. |
| [database-connection-settings-guidelines.md](standards/database-connection-settings-guidelines.md) | Connection settings, pooling, opening connections, pool metrics, RCSI and compatibility level. |
| [database-indexing-guidelines.md](standards/database-indexing-guidelines.md) | Clustered keys, filtered indexes on active rows, foreign key and covering indexes, column types that keep seeks, indexes in migrations. |
| [logging-strategy-recommendations.md](standards/logging-strategy-recommendations.md) | Log levels, structured logging, `[LoggerMessage]` EventId ranges, what each layer logs. |
| [naming-guidelines.md](standards/naming-guidelines.md) | Classes, interfaces, variables — follows Microsoft C# conventions. |
| [security-scanning.md](standards/security-scanning.md) | Local audit for NuGet vulnerabilities, credentials, secrets. |
| [utc-time-guidelines.md](standards/utc-time-guidelines.md) | UTC everywhere: clocks, JSON, query binding, database session. |
| [xml-comments-guidelines.md](standards/xml-comments-guidelines.md) | XML-doc requirements so Swagger/OpenAPI is generated correctly. |

---

## 📂 Architecture

**High-level design decisions and cross-cutting concerns. Explains why the system works the way it does.**

| Doc | Purpose |
| --- | --- |
| [allowed-hosts.md](architecture/allowed-hosts.md) | `AllowedHosts` config — prevents host header injection. |
| [api-pipeline.md](architecture/api-pipeline.md) | Inbound middleware from ApiPipeline.NET: order, forwarded headers, correlation IDs, security headers/CSP, CORS, rate limiting, compression, request limits. |
| [asm-authorization.md](architecture/asm-authorization.md) | `[AsmAuthorize]` module permissions, checked per selected position. |
| [dapper-hybrid-approach.md](architecture/dapper-hybrid-approach.md) | Direct Dapper reads + shared base repository for writes. |
| [error-contract.md](architecture/error-contract.md) | Why errors use the `Response<ApiError>` envelope, not ProblemDetails; Result and exception status mapping. |
| [exception-handling.md](architecture/exception-handling.md) | `UseExceptionHandler` + `ApiExceptionHandler`, exception mapping, ErrorId. |
| [health-checks.md](architecture/health-checks.md) | Kubernetes/container health probe endpoints. |
| [idempotency-analysis.md](architecture/idempotency-analysis.md) | HTTP-method idempotency (PUT, PATCH, DELETE, batches) and the `Idempotency-Key` header on POST creates. |
| [opentelemetry-integration.md](architecture/opentelemetry-integration.md) | Distributed tracing, metrics, structured logs. |
| [project-structure.md](architecture/project-structure.md) | Folder layout of the five source projects (Api, Business, Core, Infrastructure, Util) and where new code goes. |
| [resilience.md](architecture/resilience.md) | Outbound HTTP resilience with HttpResilience.NET: config, pipeline diagram, SSO/MIS/ASM failure scenarios. |
| [security-configuration-comparison.md](architecture/security-configuration-comparison.md) | AllowedHosts vs CSP vs CORS — when each applies. |
| [service-registration-layering.md](architecture/service-registration-layering.md) | Dual SSO/MIS/ASM registration across Infrastructure and Business. |
| [sso-authentication.md](architecture/sso-authentication.md) | SSOv2 authentication, PKCE exchange, renewal, logout and WSO2 introspection. |
| [survey-feature-gap-analysis.md](architecture/survey-feature-gap-analysis.md) | Features GSS lacks compared with Microsoft Forms, Google Forms and Zoho Forms, by area, with gap IDs, priorities, a phased roadmap and a status tracker. |
| [survey-host-embedding.md](architecture/survey-host-embedding.md) | How EMS and ERS show surveys today, the interim legacy survey entry (`/embed/legacy`, built) and the step-by-step move to the new GSS embed with launch tickets (proposal; shared launch building blocks built). |
| [survey-legacy-url-compatibility.md](architecture/survey-legacy-url-compatibility.md) | The gss-ui survey entry that answers the legacy GSS survey URLs (EMS and ERS change only their `Gss:SurveyUrl` setting), so the MVC app can be retired: plan, design, implementation status and how the entry itself is retired after the move to launches. |
| [validation-filter.md](architecture/validation-filter.md) | Automatic FluentValidation pipeline for requests. |

---

## 📂 Guides

**Step-by-step how-to documentation for specific features.**

| Doc | Purpose |
| --- | --- |
| [dbup-migrations.md](guides/dbup-migrations.md) | **Current** migration workflow (SQL-first with DbUp). |
| [docker-compose.md](guides/docker-compose.md) | Run the API with database, Redis and a telemetry dashboard in containers. |
| [httpclient-factory.md](guides/httpclient-factory.md) | Typed `IHttpClientFactory` clients for SSO/MIS/ASM: registration, `HttpServiceBase`, headers, failure mapping, transaction rule. |
| [hybrid-caching.md](guides/hybrid-caching.md) | Server-side caching (`Caching.NET`: InMemory, Redis, Hybrid). |
| [local-secrets.md](guides/local-secrets.md) | Local secrets in one git-ignored `.env` shared by the API and Compose: setup, precedence, troubleshooting. |
| [mapster-code-generation-guide.md](guides/mapster-code-generation-guide.md) | Mapster mapping guide: `IRegister` configs compiled in strict mode at startup (the file name is historical; no code generation). |
| [performance-optimization-guide.md](guides/performance-optimization-guide.md) | Measurement workflow and checklist for database, HTTP, caching and serialization tuning; no benchmark numbers are claimed. |
| [sonarqube-setup-guide.md](guides/sonarqube-setup-guide.md) | Local SonarQube SAST (SonarCloud or self-hosted). |
| [swagger-ui.md](guides/swagger-ui.md) | Swagger UI over the `Microsoft.AspNetCore.OpenApi` document: setup, CSP, version substitution. |

---

## 📂 Features

**One doc per business feature: data, endpoints, rules and scope. Each follows the [feature doc template](documentation-standards.md#feature-doc-template).**

| Doc | Purpose |
| --- | --- |
| [question-responses-feature.md](features/question-responses-feature.md) | Question responses: a question's ordered answer options. |
| [questions-feature.md](features/questions-feature.md) | Questions: the question bank, types, translations and single-checkbox options. |
| [reference-data-feature.md](features/reference-data-feature.md) | Signed-in user's positions and ASM entries, manageable departments, MIS departments, roles and positions. |
| [regular-expressions-feature.md](features/regular-expressions-feature.md) | Regular expressions: shared validation patterns for text questions. |
| [responses-feature.md](features/responses-feature.md) | Responses: reusable answer option texts and their lock once surveys use them. |
| [sections-feature.md](features/sections-feature.md) | Sections: department-owned groups of a survey's questions. |
| [survey-design-feature.md](features/survey-design-feature.md) | Survey design: themes, overrides, thank-you page, design images and history. |
| [survey-render-feature.md](features/survey-render-feature.md) | Survey render: everything needed to draw a survey in one request. |
| [survey-results-feature.md](features/survey-results-feature.md) | Survey results: a survey's response summary, per question counts, averages and latest answers. |
| [survey-response-export-feature.md](features/survey-response-export-feature.md) | Survey response export: every response as one Excel or CSV file, downloaded at once or prepared in the background. |
| [survey-responses-feature.md](features/survey-responses-feature.md) | Survey responses: a survey's respondents page by page and one response with its answers; anonymity rules. |
| [survey-share-links-feature.md](features/survey-share-links-feature.md) | Survey share links: signed-in and public links (token storage and key rotation, Turnstile CAPTCHA, rate limits) that collect answers without a host app; the gss-ui pages are still to do. |
| [survey-sub-types-feature.md](features/survey-sub-types-feature.md) | Survey sub-types: second level under a survey type; reference for the legacy-table conventions. |
| [survey-types-feature.md](features/survey-types-feature.md) | Survey types: department-owned first level of classification. |
| [surveys-feature.md](features/surveys-feature.md) | Surveys: list and wizard steps (basic info, questions and layout, field rules, languages, schedule, owners, coverage), progress, publishing, clone and assignment. |

---

## 📂 Testing

**Test projects, commands, isolation rules and the architecture-rule inventory.**

| Doc | Purpose |
| --- | --- |
| [architecture-testing-guide.md](testing/architecture-testing-guide.md) | NetArchTest and repository rules (`GSS.ArchitectureTests`): layer boundaries, naming, configuration, migrations, scaffold and documentation checks, with a per-file inventory. |
| [testing-comprehensive-guide.md](testing/testing-comprehensive-guide.md) | Test projects, commands, unit and integration isolation rules, coverage scripts, writing tests. |

### Commands

```bash
pwsh scripts/run-tests.ps1 -TestType Unit              # Unit, then architecture tests
pwsh scripts/run-tests.ps1 -TestType Architecture      # Architecture rules only
pwsh scripts/run-tests.ps1 -TestType Integration       # Sequential; needs local SQL Server (gss_test)
pwsh scripts/run-coverage.ps1 -TestType Unit -ReportType Html  # Coverage report
```

---

## Conventions for This Index

- Every topic doc MUST appear in its folder's inventory table with a truthful one-line description. Quick Start may link to the same topic for navigation.
- Docs are listed alphabetically within each folder.
- When adding a doc: place it in the correct folder, add an entry here, and follow the [document template](documentation-standards.md#document-template).
