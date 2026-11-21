# DbUp Migrations

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Startup Behavior](#startup-behavior)
- [Configuration](#configuration)
- [Adding a Migration](#adding-a-migration)
- [Transaction Modes](#transaction-modes)
- [Seed Scripts](#seed-scripts)
- [Deployment Rules](#deployment-rules)
- [Troubleshooting](#troubleshooting)
- [References](#references)

---

## Overview

GSS embeds database migration and seed scripts in `GSS.Infrastructure` and runs them with DbUp during startup when `DatabaseMigration:Enabled` is true. The database must already exist; the application never creates a deployment database.

The scaffold currently ships one generic migration for idempotency-key storage. Feature migrations are appended after it.

## Startup Behavior

`DatabaseMigrationInitFilter` runs before the middleware pipeline is built:

1. Opens an unpooled lock connection using the validated write settings (application name suffixed `-migrations`). A missing database fails with its name and server.
2. Takes the migration lock (`MigrationLock`): a session-owned SQL Server application lock (`sp_getapplock`) on the resource `dbup-migrations:dbo.Schemaversions` (`MigrationJournal.LockResource`) unless `MigrationLockResource` overrides it. Its legacy lowercase casing remains stable across the journal-table display-name change so mixed-version pods still share one lock. If another instance holds it, the pod logs that it is waiting and waits up to `AdvisoryLockTimeoutSeconds`; a timeout throws.
3. DbUp journals into `dbo.SchemaVersions`. GSS creates no schema: the journal and every application table live in `dbo`, so scripts create tables as `[dbo].[name]` and never run `CREATE SCHEMA` (`SchemaUsageTests`). The database belongs to this service; another service sharing it would share the journal and the migration lock.
4. Executes pending migrations in name order, each statement under `SET LOCK_TIMEOUT` (`LockTimeoutSeconds`).
5. Executes pending seed scripts for `AppSettings:Environment`.
6. Releases the lock. Closing the unpooled lock connection ends its session, so a crashed instance releases it too.

During a rolling deploy one pod migrates while the others wait at step 2; when it finishes they take the lock in turn, find nothing pending and start. Migration or seed failure throws and prevents the host from starting. A pod must not serve against an unverified schema.

The startup filter runs before Kestrel listens, so a waiting pod fails its startup probe until it proceeds. Give the startup probe at least `AdvisoryLockTimeoutSeconds` plus the longest migration.

## Configuration

The `DatabaseMigration` section supports:

| Key | Default | Meaning |
| --- | --- | --- |
| `Enabled` | `false` in the options type; `true` in tracked Development settings | Run migrations and environment seeds at startup. |
| `MigrationLockResource` | derived | Optional explicit `sp_getapplock` resource (at most 255 characters). Normally leave unset. |
| `AdvisoryLockTimeoutSeconds` | `600` | Maximum wait for another instance's migration lock. Covers the longest migration (scripts may run up to 10 minutes). |
| `LockTimeoutSeconds` | `5` | `SET LOCK_TIMEOUT` for every migration and seed statement; `0` waits indefinitely. |
| `LockTimeoutAttempts` | `3` | Attempts, 3 seconds apart, for a script that fails with lock timeout (error 1222). |

Use environment variables for deployment overrides, for example `DatabaseMigration__Enabled=true`.

## Adding a Migration

1. Create a file under `src/GSS.Infrastructure/DbUp/Migrations` named:

   ```text
   yyyyMMdd-HHmmss-TICKET-NNN-Description.sql
   ```

2. Make the script safe for rolling deployment. Prefer expand/contract changes so old and new pods can run concurrently.
3. Make reruns harmless (`IF EXISTS`, `IF NOT EXISTS`, guarded catalog checks).
4. Run the architecture tests. `EmbeddedScripts_MatchAppendOnlyList` fails because the embedded script is missing from `KnownScripts`.
5. Add the script to `KnownScripts` in `tests/GSS.ArchitectureTests/MigrationScriptTests.cs` as `("Migrations.<file>.sql", "<sha256>")` (seeds: `Seeds.{Environment}.<file>.sql`). Use a placeholder hash first; `EmbeddedScripts_MatchRecordedHashes` then prints the actual SHA-256 (line endings and BOM ignored) in its failure message.
6. Run the architecture and integration tests.

Never rename, delete, or edit a recorded script. DbUp journals by name and will not re-run changed content in an environment where the name is already recorded. Correct a mistake with a later migration.

## Transaction Modes

Ordinary scripts run one per transaction. This allows a committed schema/type change from one script to be visible to the next.

A script whose name ends in `-NoTransaction.sql` runs outside a transaction. Use that suffix only for operations that cannot run inside a user transaction (e.g., a resumable online index build, `CREATE INDEX ... WITH (ONLINE = ON, RESUMABLE = ON)`, or `ALTER DATABASE`). `MigrationBatches` preserves global script order while grouping consecutive scripts by transaction mode.

`LockTimeoutPreprocessor` prepends `SET LOCK_TIMEOUT` to every script as its own batch (`GO`), so a script may still start with a statement that must be first in its batch (`CREATE PROCEDURE`, `CREATE VIEW`). DDL that waits behind a running query therefore fails after a few seconds instead of making every new query queue behind it. The filter retries a script that failed with lock timeout up to `LockTimeoutAttempts` times; the failed script rolled back, and a `-NoTransaction` script must be re-runnable (every script is). It does not retry other SQL or data errors.

## Seed Scripts

Environment seeds are embedded from `src/GSS.Infrastructure/DbUp/Seeds/{Environment}/`, where `{Environment}` is the `AppSettings:Environment` value (`Development`, `Testing`, `QA`, `UAT` or `Production`).

The scaffold ships no seed scripts and no `Seeds` folder; create the folder with the first seed. Use seeds only for environment-specific reference/setup data, not for schema changes. Seeds are journaled and follow the same append-only rule.

## Deployment Rules

- Apply migrations with an identity allowed to create and alter tables in `dbo` (for example `db_ddladmin`) but not required to create databases or schemas.
- Keep migrations backward compatible until all old pods are gone.
- Avoid long table rewrites and unbounded data updates in startup migrations; plan large changes as explicit operational work.
- Review locks and statement duration on representative data.
- Back up and rehearse rollback before destructive changes.
- Do not disable migrations merely to hide a failing script; diagnose and correct it with a new script.

## Troubleshooting

- **Database does not exist:** create it outside the API and verify `DbConnectionSettings:Write`.
- **Migration lock timeout:** another instance may still be migrating. Find the holder with `SELECT request_session_id, resource_description FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION'` and inspect its logs before increasing the timeout.
- **Statement lock timeout:** find the session holding the conflicting lock. The filter retries only the configured number of times.
- **Script hash failure** (`EmbeddedScripts_MatchRecordedHashes`): restore the recorded script content and create a new migration for the correction.
- **Seed did not run:** confirm `AppSettings:Environment`, embedded resource naming, and that the seed is new to that environment's journal.

## References

- [DbUp documentation](https://dbup.readthedocs.io/)
- [Database connection settings](../standards/database-connection-settings-guidelines.md)
- [SQL Server locking](https://learn.microsoft.com/en-us/sql/t-sql/statements/lock-timeout-transact-sql)
