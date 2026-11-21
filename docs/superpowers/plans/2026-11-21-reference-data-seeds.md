# Reference Data Seeds Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Validate the supplied reference-data snapshot and add insert-only DbUp seeds for Development, QA, UAT, and Production.

**Architecture:** Four environment-scoped embedded SQL resources contain identical logical content because startup loads only `GSS.Infrastructure.DbUp.Seeds.<Environment>`. Each script inserts missing primary keys in dependency order under `IDENTITY_INSERT`; existing IDs remain untouched. Architecture tests pin the artifacts and safety rules, and an integration test executes a seed twice against SQL Server.

**Tech Stack:** SQL Server, DbUp embedded resources, .NET 10, xUnit, FluentAssertions, Microsoft.Data.SqlClient.

**Spec:** `docs/superpowers/specs/2026-11-21-reference-data-seeds-design.md`

## Global Constraints

- Seed exactly 16 `CodeGroup`, 66 `Code`, 2,632 `MisEntity`, and 5 `RegularExpression` rows.
- Skip existing primary keys without comparing or changing any other column.
- Use `[dbo]` two-part names only; never use the source database name `GSS`.
- Do not create, alter, update, merge, or delete schema or data.
- Preserve supplied identity values with balanced `IDENTITY_INSERT ON/OFF` statements.
- Seed in this order: `CodeGroup`, `Code`, `MisEntity`, `RegularExpression`.
- Do not add a `Testing` seed.
- Keep all four environment scripts byte-for-byte identical except their paths.

## Review Focus

- Existing IDs with different values remain unchanged; preload and recheck a sentinel row.
- Partially populated tables receive all missing IDs without primary-key failures.
- Explicit identities leave the next generated value above the supplied maximum.
- Regex backslashes, apostrophes, Unicode, empty strings, and nulls survive transformation.
- Re-executing the script is a no-op.

---

### Task 1: Pin the seed artifact contract

**Files:**
- Create: `tests/GSS.ArchitectureTests/SeedScriptTests.cs`
- Modify: `tests/GSS.ArchitectureTests/SchemaUsageTests.cs` only if its recursive DbUp scan needs adjustment.

**Interfaces:**
- Consumes: Embedded resources under `GSS.Infrastructure.DbUp.Seeds.<Environment>`.
- Produces: A manifest and safety contract for all four seed scripts.

- [ ] **Step 1: Write failing architecture tests**

Add literal expectations for exactly these resources:

- `Seeds.Development.20261121-110000-GSS-005-Survey-Reference-Data.sql`
- `Seeds.QA.20261121-110000-GSS-005-Survey-Reference-Data.sql`
- `Seeds.UAT.20261121-110000-GSS-005-Survey-Reference-Data.sql`
- `Seeds.Production.20261121-110000-GSS-005-Survey-Reference-Data.sql`

Tests assert identical normalized SHA-256 content, no `Seeds.Testing`, no case-insensitive `CREATE`/`ALTER`/`DROP`/`UPDATE`/`DELETE`/`MERGE`, no `GSS.dbo` or three-part names, exact guarded-insert counts per table, balanced `IDENTITY_INSERT`, and required table order.

- [ ] **Step 2: Run tests and verify RED**

Run: `dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --filter "FullyQualifiedName~SeedScriptTests|FullyQualifiedName~SchemaUsageTests" --no-restore -m:1 -nr:false`

Expected: seed tests fail because the four resources do not exist; existing schema tests pass.

- [ ] **Step 3: Commit the failing tests**

Run: `git add tests/GSS.ArchitectureTests/SeedScriptTests.cs tests/GSS.ArchitectureTests/SchemaUsageTests.cs && git commit -m "test: define reference seed contract"`

### Task 2: Validate and generate the insert-only seeds

**Files:**
- Create: `src/GSS.Infrastructure/DbUp/Seeds/Development/20261121-110000-GSS-005-Survey-Reference-Data.sql`
- Create: `src/GSS.Infrastructure/DbUp/Seeds/QA/20261121-110000-GSS-005-Survey-Reference-Data.sql`
- Create: `src/GSS.Infrastructure/DbUp/Seeds/UAT/20261121-110000-GSS-005-Survey-Reference-Data.sql`
- Create: `src/GSS.Infrastructure/DbUp/Seeds/Production/20261121-110000-GSS-005-Survey-Reference-Data.sql`
- Modify: `tests/GSS.ArchitectureTests/SeedScriptTests.cs` only to record the generated normalized hash.

**Interfaces:**
- Consumes: `/Users/vishalpatel/.codex/attachments/829f6b8b-b3c7-4088-907f-863e0abf0244/Pasted text.txt` and `20261121-100000-GSS-002-Survey-Tables.sql`.
- Produces: Four identical embedded SQL scripts satisfying Task 1.

- [ ] **Step 1: Validate the source snapshot**

Mechanically parse the four insert sets and reject generation unless row counts match, insert columns match migrated columns, value counts match column counts, primary keys are unique, `Code.CodeGroupId` values exist, strings fit their migrated lengths, required values are non-null, all non-null `MisEntity.ParentEntityId` values exist, and the four pasted table definitions match the migration's types, nullability, defaults, keys, foreign key, and `IX_Code_CodeGroupId` index. Report table, primary key, column, and value for any failure; do not silently repair data.

- [ ] **Step 2: Generate the canonical Development script**

Discard source DDL and `GO`; order sections `CodeGroup`, `Code`, `MisEntity`, `RegularExpression`; replace `GSS.dbo.<Table>` with `[dbo].[<Table>]`; wrap each section in `IDENTITY_INSERT ON/OFF`; guard every insert with `IF NOT EXISTS` on its primary key; retain all supplied literals exactly; add a header documenting counts and insert-only behavior.

- [ ] **Step 3: Copy canonical bytes to QA, UAT, and Production**

Copy without environment-specific edits, verify all four hashes are identical, and record the normalized hash in `SeedScriptTests`.

- [ ] **Step 4: Run architecture tests and verify GREEN**

Run: `dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --filter "FullyQualifiedName~SeedScriptTests|FullyQualifiedName~SchemaUsageTests" --no-restore -m:1 -nr:false`

Expected: all selected tests pass.

- [ ] **Step 5: Commit the artifacts**

Run: `git add src/GSS.Infrastructure/DbUp/Seeds tests/GSS.ArchitectureTests/SeedScriptTests.cs && git commit -m "feat: seed survey reference data"`

### Task 3: Prove insert-only behavior against SQL Server

**Files:**
- Create: `tests/GSS.IntegrationTests/Persistence/SeedScriptIntegrationTests.cs`

**Interfaces:**
- Consumes: The embedded Development seed and `TestDatabaseSettings.ConnectionString()`.
- Produces: SQL Server proof of population, conflict preservation, repeatability, and identity state.

- [ ] **Step 1: Write the integration test**

Create `SeedScriptIntegrationTests.Seed_InsertsMissingRows_PreservesExistingRows_AndIsRepeatable` in `IntegrationDatabase`. Start migrations, reset the database, preload `CodeGroupId=1` as `existing sentinel`, load the Development resource, and execute it as one `SqlCommand` inside a transaction. Assert counts `16/66/2632/5`, sentinel preservation, representative Unicode/null/empty-string/regex values, and `IDENT_CURRENT` values `16/66/12895/5`. Execute the script again and reassert the same outcomes, then roll back.

- [ ] **Step 2: Run the integration test**

Run: `dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --filter FullyQualifiedName~SeedScriptIntegrationTests --no-restore -m:1 -nr:false`

Expected: one passing test and no persisted rows after rollback.

- [ ] **Step 3: Run focused migration and schema gates**

Run:

```bash
dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --filter "FullyQualifiedName~MigrationScriptTests|FullyQualifiedName~SeedScriptTests|FullyQualifiedName~SchemaUsageTests" --no-restore -m:1 -nr:false
dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --filter "FullyQualifiedName~SeedScriptIntegrationTests|FullyQualifiedName~SchemaDesignIntegrationTests|FullyQualifiedName~TestDatabaseIsolationTests.Migrations_UseDbo_AndCreateNoSchema" --no-restore -m:1 -nr:false
```

Expected: all selected tests pass.

- [ ] **Step 4: Run complete verification**

Run:

```bash
dotnet build GSS.slnx --no-restore -m:1 -nr:false
dotnet test GSS.slnx --no-build --no-restore -m:1 -nr:false
git diff --check
```

Expected: zero build warnings/errors, all tests pass, and no whitespace errors.

- [ ] **Step 5: Commit the integration proof**

Run: `git add tests/GSS.IntegrationTests/Persistence/SeedScriptIntegrationTests.cs && git commit -m "test: verify reference seed behavior"`
