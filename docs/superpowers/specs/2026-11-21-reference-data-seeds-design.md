# Reference Data Seeds Design

## Intent

Load the supplied reference-data snapshot into every supported deployed environment—Development, QA, UAT, and Production—using the repository's existing environment-scoped DbUp seed mechanism.

## Goals

- Seed the supplied 16 `CodeGroup`, 66 `Code`, 2,632 `MisEntity`, and 5 `RegularExpression` rows in every environment.
- Preserve every existing row. A matching primary key skips the supplied row even when other column values differ.
- Make each script safe to retry after deployment failure and safe to run against partially populated tables.
- Preserve the supplied primary keys and advance each identity correctly.
- Validate the seed data against the existing migrated table definitions and relationships.

## Non-goals and Anti-goals

- Do not create or alter tables; the existing survey migration owns schema.
- Do not update, merge, delete, or reconcile existing data.
- Do not hard-code a database name such as `GSS`; use `[dbo]` objects in the configured database.
- Do not change the DbUp seed loader or introduce a shared-seed namespace.
- Do not include the `Testing` environment unless separately requested.

## Constraints

- Create one self-contained script in each of `DbUp/Seeds/Development`, `QA`, `UAT`, and `Production` because the current loader executes only the namespace matching `AppSettings:Environment`.
- The four scripts contain the same logical snapshot and behavior.
- Insert in dependency order: `CodeGroup`, `Code`, `MisEntity`, then `RegularExpression`.
- Use `SET IDENTITY_INSERT [dbo].[Table] ON/OFF` around each table's inserts because supplied identity values must be retained.
- Each source row uses an `IF NOT EXISTS` primary-key guard; an existing ID is untouched.
- Keep each environment's script transactional through the existing DbUp per-script transaction.

## Approaches

### Selected: Four environment-scoped scripts

Create an equivalent seed script in each existing environment folder. This works with the current loader, keeps deployment behavior explicit, and avoids runtime changes. The tradeoff is duplicated SQL artifacts.

### Rejected: Shared seed plus environment-specific seeds

Add a common namespace and change the loader to execute it before the selected environment. This reduces duplication but expands startup behavior, journal sequencing, and test scope for no current environment-specific difference.

### Rejected: Upsert snapshot

Use `MERGE` or update statements to synchronize existing rows. This violates the requirement to skip existing IDs and risks overwriting Production data.

## Validation

- Confirm every insert has the same number of columns and values and fits the migrated column type, nullability, and maximum length.
- Confirm primary keys are unique within each supplied table.
- Confirm every `Code.CodeGroupId` exists in the supplied or existing `CodeGroup` set.
- Confirm every non-null `MisEntity.ParentEntityId` is either supplied or may already exist; insert order must not rely on an unenforced self-reference.
- Confirm the scripts contain no table DDL, no three-part database names, and no update/delete clauses.
- Add architecture coverage for all four embedded environment scripts, identical normalized content, naming convention, and insert-only guards.
- Run the seed scripts against the integration database twice: the first run inserts missing rows; the second run changes nothing and existing conflicting rows remain unchanged.

## Rollback

The seed is intentionally non-destructive and has no automatic data rollback. Removing rows after deployment could delete pre-existing data with the same IDs, so any rollback must be a separately reviewed script targeting only rows proven to have been inserted by this release.
