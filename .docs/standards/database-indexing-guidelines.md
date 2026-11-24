# Database Indexing

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Clustered Key](#clustered-key)
- [Active Rows and Filtered Indexes](#active-rows-and-filtered-indexes)
- [Foreign Keys](#foreign-keys)
- [Covering Indexes](#covering-indexes)
- [Paging and Totals](#paging-and-totals)
- [Column Types That Keep Seeks](#column-types-that-keep-seeks)
- [Writing Sargable Predicates](#writing-sargable-predicates)
- [Creating Indexes in Migrations](#creating-indexes-in-migrations)
- [Plans and Statistics](#plans-and-statistics)
- [Enforced by Tests](#enforced-by-tests)
- [References](#references)

---

## Overview

Every request path at 1000 requests per second must reach its rows with an index seek. A scan that takes 20 ms on a developer's table holds a pooled connection, locks and a worker thread for that long on every call, and the pool queues behind it. This standard says which indexes a feature adds with its tables, how queries must be written so SQL Server can use them, and what the tests enforce.

**When external guidance conflicts:** This standard takes precedence. SQL Server documentation describes what the engine supports; where it allows a choice, the rules below are GSS's.

Feature examples below are illustrative (`Member`, `Item`); GSS ships no feature tables.

## Clustered Key

Every table has a clustered primary key on an `INT IDENTITY(1,1)` column (named `id` in new tables, after the entity in legacy ones such as `SurveyTypeId` and `SurveySubTypeId`; the shared reads address it as `$IDENTITY`). It is narrow, ever-increasing (inserts append, no page splits) and it is what the shared reads use: `GetByIdAsync`, `FindByIdsAsync` and `GetPagedAfterAsync` (`[id] > @AfterId ORDER BY [id]`) are all clustered index seeks with no other index. Do not create heaps, and do not cluster on a GUID or a business key.

## Active Rows and Filtered Indexes

Every shared read filters the soft-delete flag (`[IsDeleted] = 0`; the examples below use the `[isactive] = 1` form of a new table). A feature's lookup on another column gets a nonclustered index filtered to active rows, so deleted rows neither take space in it nor cost reads:

```sql
CREATE INDEX [ix_member_email] ON [dbo].[member] ([email]) WHERE [isactive] = 1;
```

- The query must state the filter **as a literal** (`AND [isactive] = 1`), never as a parameter: SQL Server uses a filtered index only when the literal predicate proves it applies, and a cached plan for `@IsActive` cannot. The base repository's SQL already writes the literal.
- A business key that must be unique among active rows is a unique filtered index (`CREATE UNIQUE INDEX ... WHERE [isactive] = 1`): a deleted row's value can be reused, and a race that the service check missed fails with 2627/2601, which the API answers with 409.
- Filtered indexes need `ANSI_NULLS`, `QUOTED_IDENTIFIER` and the other required SET options on, both to create them and for every insert or update of the table. SqlClient (the API and DbUp) sets them; `sqlcmd` without `-I` leaves `QUOTED_IDENTIFIER` off, so run hand-applied scripts with `sqlcmd -I`.

## Foreign Keys

Index every foreign key column (the column set, in the key's order, as the index's leading columns). SQL Server does not do it for you. Without it, deleting or updating a parent row scans the child table under locks, and the existence checks the services run before deletes (`ValidateDeleteAsync`) scan too.

```sql
CREATE INDEX [ix_assignment_memberid] ON [dbo].[assignment] ([memberid]) WHERE [isactive] = 1;
```

A filtered index serves the active-row queries; when the parent's delete must also find soft-deleted children, leave the foreign key's index unfiltered.

## Covering Indexes

A nonclustered index seek that needs columns outside the index does a key lookup per row into the clustered index. For a hot list query that returns many rows, add those columns with `INCLUDE`:

```sql
CREATE INDEX [ix_item_categoryid] ON [dbo].[item] ([categoryid], [id]) INCLUDE ([name], [price]) WHERE [isactive] = 1;
```

Cover only what the hot query selects. The shared `SelectSql` selects every column, so covering it means copying the table; a list endpoint that needs few columns gets its own select list and its own covering index instead.

## Paging and Totals

- `GetPagedAfterAsync` (keyset) costs the same at any depth: a seek to `@AfterId` and `Take` rows. Use it for anything a client scrolls through.
- `GetPagedAsync` (`OFFSET`) reads and discards every earlier row: page 1,000 of 50 reads 50,000 rows. Keep it to shallow, page-numbered grids.
- A feature's keyset page ordered by something other than `id` needs an index on `(sort column, id)` and the predicate `([sort] > @Last OR ([sort] = @Last AND [id] > @LastId))`.
- `includeTotal` runs `COUNT(*)` over every active row on each call (the base skips it on a last page). At request rate on a large table it is the most expensive part of the page. Ask for totals only when the client shows them, and let a filtered index on `[isactive] = 1` keep the count small.

## Column Types That Keep Seeks

When a parameter's type differs from the column's, SQL Server converts the lower-precedence side. If that is the column, every row is converted and the index cannot be sought (`CONVERT_IMPLICIT` on the column in the plan).

| Parameter sent by Dapper | Use this column type | Not this (the column gets converted and scanned) |
| --- | --- | --- |
| `string` → `nvarchar(4000)` | `nvarchar(n)` | `varchar(n)` or `char(n)` in a `WHERE` or join. Use `DbString { IsAnsi = true }` if a column must stay `varchar` |
| `DateTime` → `datetime2` (`DapperSettings`) | `datetime2(7)`, or `datetimeoffset` (the parameter is converted, not the column) | `datetime`, `smalldatetime` |
| `decimal` → `decimal` | `decimal(p,s)` with an explicit `sqlType` on batch columns | `money`, `float` |
| `int` → `int` | `int` | `bigint` key compared to `int` is fine; `varchar` holding numbers is not |

## Writing Sargable Predicates

- Never wrap the column: `WHERE YEAR([created]) = @Year` and `WHERE LOWER([email]) = @Email` scan. Write a range (`[created] >= @From AND [created] < @To`) and compare case-insensitively through the column's collation.
- `LIKE @Prefix + '%'` seeks; `LIKE '%' + @Text + '%'` scans. Search features need full-text or a search service, not `LIKE`.
- `OR` across different columns often scans; split it into `UNION ALL` of two seeks when it is hot.
- `[id] IN @Ids` with 10 or more integers is a `STRING_SPLIT` join (`DapperSettings`); SQL Server estimates 50 rows for it, which suits batch sizes up to `BatchLimits.MaxBatchSize`.

## Creating Indexes in Migrations

Add an index in the migration of the feature that needs it, guarded so the script re-runs harmlessly (`IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = ... AND object_id = OBJECT_ID(...))`).

- On a table that already holds data in production, an index build blocks writes to it for its duration. `WITH (ONLINE = ON)` avoids that on Enterprise, Developer and Azure SQL editions only; Standard and Express reject it. A resumable build (`ONLINE = ON, RESUMABLE = ON`) cannot run in a transaction: name the script `...-NoTransaction.sql`.
- Startup migrations run under `SET LOCK_TIMEOUT` (`DatabaseMigration:LockTimeoutSeconds`) and their scripts may run for up to 10 minutes. Build a large index on a big table as planned operational work, not in a startup migration.
- Never rebuild or reorganize indexes from a migration; that is database maintenance.

## Plans and Statistics

- Keep `AUTO_CREATE_STATISTICS` and `AUTO_UPDATE_STATISTICS` on (SQL Server's defaults).
- Turn on Query Store (`ALTER DATABASE [gss] SET QUERY_STORE = ON;`, on by default for databases created on SQL Server 2022). It records each query's plans and runtimes, shows the top resource consumers, and lets a DBA force the last good plan after a regression.
- Check a new feature query's actual plan on representative data before merging: seeks, no `CONVERT_IMPLICIT` on a column, no key lookup per row on a hot list, and estimated rows close to actual rows.

## Enforced by Tests

`SchemaDesignIntegrationTests` checks every table the migrations create in `dbo` (test-only tables, named `*_probe`, are excluded):

- every table has a clustered index (no heaps);
- every foreign key's columns lead some index of the child table;
- no column uses the legacy `datetime` or `smalldatetime` types.

`TestDatabaseIsolationTests.NoColumn_UsesTheMoneyType` rejects `money` and `smallmoney` columns. The rest of this standard (filtered indexes on lookups, covering, sargable predicates) is checked in review against the query's plan.

## References

- [Clustered and nonclustered indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/clustered-and-nonclustered-indexes-described)
- [Create filtered indexes](https://learn.microsoft.com/en-us/sql/relational-databases/indexes/create-filtered-indexes)
- [Data type precedence](https://learn.microsoft.com/en-us/sql/t-sql/data-types/data-type-precedence-transact-sql)
- [Monitoring performance by using the Query Store](https://learn.microsoft.com/en-us/sql/relational-databases/performance/monitoring-performance-by-using-the-query-store)
- [Database connection settings](database-connection-settings-guidelines.md)
- [Dapper hybrid approach](../architecture/dapper-hybrid-approach.md)
