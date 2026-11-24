# Dapper Repository Architecture

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Contracts and Responsibilities](#contracts-and-responsibilities)
- [Read Path](#read-path)
- [Write Path](#write-path)
- [Transactions and Retries](#transactions-and-retries)
- [Adding a Feature Repository](#adding-a-feature-repository)
- [Verification](#verification)
- [References](#references)

---

## Overview

GSS uses hand-written Dapper SQL behind shared repository contracts. Concrete feature repositories supply table-specific SQL and columns; `DapperRepositoryBase<T>` owns the common active-row reads, audit stamping, single-row writes, set-based range writes, connection selection, and transaction participation. GSS does not contain a query-builder helper or a shipped feature repository.

## Contracts and Responsibilities

| Location | Responsibility |
| --- | --- |
| `src/GSS.Core/Interfaces/Base/IRepository.cs` | Persistence contract used by Business services. |
| `src/GSS.Infrastructure/Repositories/Base/DapperRepositoryBase.cs` | Shared SQL Server implementation for `EntityBase` types. |
| `src/GSS.Infrastructure/Interfaces/IDapperConnectionFactory.cs` | Creates read and write connections. |
| `src/GSS.Infrastructure/Interfaces/IDapperTransactionManager.cs` | Owns the current Unit of Work transaction and enforces one command at a time. |
| `src/GSS.Core/Interfaces/Base/IUnitOfWork.cs` | Transaction boundary exposed to Business services. |

Each concrete repository defines stable metadata and SQL:

- `TableName`, `Schema`, and `SelectSql`;
- `BatchColumns` for set-based inserts and updates;
- `BuildInsertSql()` and `BuildUpdateSql()` for single-row writes;
- any feature-specific read SQL.

The base caches generated SQL once per concrete repository type. Those members must not depend on instance or mutable state.

## Read Path

The base implements these common reads from `SelectSql`:

- `GetByIdAsync` and `GetAllAsync` for active rows;
- `FindByIdsAsync` and existence checks;
- `GetPagedAsync` for 1-based page-number pagination;
- `GetPagedAfterAsync` for ID-cursor pagination.

Both paging methods return `PageSlice<T>`, request one extra row to determine whether another page exists, and calculate a total only when `includeTotal` is true. Use cursor paging for an indexed, monotonic ID traversal; use page-number paging where callers require an offset-based grid.

Feature-specific reads compose a constant select list with a parameterized predicate and call the protected query helpers. List reads return `IReadOnlyList<T>`. Never interpolate request values into SQL.

Outside a transaction, a read uses and disposes a read connection. Inside an active Unit of Work, it uses the transaction's write connection and transaction, so it can observe earlier uncommitted writes in that transaction.

`DapperSettings.EnsureConfigured()` applies process-wide Dapper settings before the first query (repository SQL build, `IdempotencyRepository`, data-access registration):

- `DateTime` and `DateTime?` parameters are sent as `datetime2`, not Dapper's default legacy `datetime` (3.33 ms precision), so audit timestamps keep every tick. Against a `datetime2` column no conversion happens; against a `datetimeoffset` column the parameter (never the column) is converted, so an index on the column is still used. Do not create legacy `datetime` columns: a `datetime2` parameter would convert the column instead and scan.
- An integer list of 10 or more items (`IN @Ids` on the identity column) is sent as one string split on the server (`STRING_SPLIT`, compatibility level 130+, checked at startup). Every such list size shares one cached plan, and a 1000-id batch check sends one parameter instead of 1000. Shorter lists are not padded: Dapper pads with NULLs, and a padded `NOT IN` would match no rows; they cost at most 9 plans.
- Strings are sent as `nvarchar`. Use `nvarchar` columns: against a `varchar` column the column is converted and an index on it is scanned (or send `DbString { IsAnsi = true }`).

## Write Path

Single-row writes run immediately. `AddAsync`, `UpdateAsync`, and `DeleteAsync` do not require a later `SaveChangesAsync` call.

The base receives `TimeProvider` and `IUserContext`. It uses `TimeProvider.GetUtcNow()` for audit timestamps and requires a positive numeric authenticated user ID for `CreatedBy` and `LastUpdatedBy`. The base writes the legacy audit columns (`IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy`) and finds each table's identity column with `$IDENTITY`. A background writer must register an explicit `IUserContext`; it must not silently record user `0`.

Range methods are set based:

- Each sends the whole batch as one JSON parameter (`@json`, written with `Utf8JsonWriter` from each column's typed values) read by `OPENJSON ... WITH` with one typed column per `BatchColumns` entry. Strings default to `NVARCHAR(MAX)`, because OPENJSON silently truncates a longer value; declare `sqlType` (for example `"NVARCHAR(200)"`) on sized string columns. A `decimal` column must declare its exact type (for example `"DECIMAL(19,6)"`): OPENJSON rounds to the declared scale without an error, so building the repository's SQL throws when it is missing.
- `AddRangeAsync` inserts with a never-matching `MERGE` whose `OUTPUT` returns each row's input position next to its new id.
- `UpdateRangeAsync` first locks the active rows (`UPDLOCK, ROWLOCK`) and writes nothing unless every id is active and distinct. The rows are sent in id order, so the seeks, and with them the locks, usually run in id order and overlapping batches queue rather than deadlock. SQL Server guarantees no lock order, so a deadlock remains possible and is handled by the retry below.
- `DeleteRangeAsync` soft-deletes the supplied rows, skipping rows already deleted.

The SQL text is independent of batch size. The shared `BatchLimits.MaxBatchSize` cap is enforced at the API filter, Business service, and repository boundaries. An ordinary range call owns its set-based statement and transaction when no Unit of Work is already active; do not wrap a single range call in an extra Unit of Work.

## Transactions and Retries

When a Unit of Work is active, every repository command participates in it. A transaction has one connection, so commands must be awaited sequentially. `IDapperTransactionManager.EnterCommand()` fails immediately if another command is already running; do not use `Task.WhenAll` for database calls in one Unit of Work.

Use a Unit of Work for a composed operation whose multiple writes must commit or roll back together. Call external SSO, MIS, or ASM services before opening it; `HttpServiceBase` rejects outbound HTTP while the scoped database transaction is active.

For a range write that owns its transaction, the base retries the whole operation once after a deadlock (error 1205) or snapshot update conflict (3960), both of which roll the transaction back (`SqlServerErrors.IsRetryableTransactionFailure`). It does not retry inside a caller-owned Unit of Work because retrying only one statement would not replay the transaction safely.

## Adding a Feature Repository

The following is an illustrative checklist; GSS ships no sample feature entity.

1. Add an entity derived from `EntityBase` and a feature repository interface in Core.
2. Add a sealed Infrastructure repository derived from `DapperRepositoryBase<TEntity>`.
3. Define one quoted select list whose aliases match the entity properties.
4. Define constant schema/table metadata, `BatchColumns`, and parameterized single-write SQL.
5. Register the interface and implementation in `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs`.
6. Add a DbUp migration and update the append-only migration manifest test.
7. Add unit or integration coverage for feature-specific SQL and rules.

For enum columns, keep `Column(...)` aligned with the single-row SQL and database cast syntax. Repository SQL identifiers are validated; do not derive schema, table, column, or cast names from user input.

## Verification

Relevant checks include:

- `DapperRepositoryBaseTests` for connection, transaction, range, audit, and cancellation behavior;
- `RepositorySqlTests` for stateless SQL metadata;
- `TransactionApiTests` (async-only transaction API) and `ParallelCallTests` (no parallel calls in `src/` outside reviewed files);
- `ClockUsageTests` for prohibited direct wall-clock reads;
- persistence integration tests (`TransactionScopeIntegrationTests`, `DapperConnectionFactoryIntegrationTests`) for real database behavior.

No performance multiplier is claimed here. Measure a concrete workload with representative data and the same database settings before making a performance assertion.

## References

- [Dapper repository](https://github.com/DapperLib/Dapper)
- [Testing guide](../testing/testing-comprehensive-guide.md)
