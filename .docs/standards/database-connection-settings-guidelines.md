# Database Connection Settings

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Configuration Contract](#configuration-contract)
- [Defaults](#defaults)
- [Fixed Settings](#fixed-settings)
- [Read Committed Snapshot](#read-committed-snapshot)
- [Compatibility Level](#compatibility-level)
- [Opening Connections](#opening-connections)
- [Pool Capacity](#pool-capacity)
- [Security](#security)
- [Troubleshooting and Monitoring](#troubleshooting-and-monitoring)
- [References](#references)

---

## Overview

All application database settings live under `DbConnectionSettings` with `Read` and `Write` children. Infrastructure binds them to `DbConnectionModel`, validates them at startup (`DbConnectionModelValidator`), and builds SQL Server connection strings (`DatabaseConnectionStrings`). Application code MUST NOT assemble connection strings from raw configuration.

**When external guidance conflicts:** This standard takes precedence. SqlClient documentation describes the connection options GSS uses, but GSS's validation rules, naming, structure, and defaults override any provider document that contradicts them.

## Configuration Contract

Each side supports:

| Setting | Meaning |
| --- | --- |
| `Host`, `Port`, `DatabaseName`, `UserId`, `Password` | Server and login. `Host`, `DatabaseName`, and `UserId` are required; `Port` is blank or 1–65535. Blank uses 1433 for a default instance, or SQL Browser for a named instance given as `Host` = `server\INSTANCE`; a port set explicitly bypasses SQL Browser. |
| `HostNameInCertificate` | The name the server certificate carries, when `Host` is an IP address, alias or load-balancer name. Keeps certificate validation instead of falling back to `Require`. |
| `SslMode` | TLS; see [Security](#security). |
| `MaxPoolSize`, `MinPoolSize` | Pool limits per pod. `MinPoolSize` must not exceed the effective `MaxPoolSize`. |
| `CommandTimeout` | Seconds a command may run; `0` = no limit. |
| `Timeout` | Connect timeout in seconds (0–1024). SqlClient also uses it as the wait for a free pooled connection. |
| `ConnectionLifetime` | Seconds after which a returned pooled connection is closed instead of reused (SqlClient `Connection Lifetime`); `0` = unlimited. |
| `ApplicationIntent` | `ReadWrite` (blank) or `ReadOnly`, case-insensitive. |
| `MultiSubnetFailover` | `true` behind an Availability Group listener or failover cluster instance. |

An unknown `SslMode` or `ApplicationIntent` value, or an out-of-range number, fails startup naming the key.

At the section level, `MaxReplicas` is the maximum simultaneous pods including rollout surge. `BehindConnectionPooler` skips the connection budget comparison.

Settings that have no SQL Server equivalent do not exist: there is no idle lifetime, keepalive, or auto-prepare setting. SqlClient prunes idle pooled connections itself, its managed network layer sets TCP keepalive, and SQL Server caches the plan of every parameterized statement (Dapper sends `sp_executesql`) without client-side preparation.

## Defaults

| Setting | GSS default |
| --- | --- |
| `Port` | blank (1433, or SQL Browser for a named instance) |
| `MaxPoolSize` | `20` per distinct pool per pod |
| `MinPoolSize` | `5` |
| `CommandTimeout` | `30` seconds |
| Connect `Timeout` | `5` seconds |
| `ConnectionLifetime` | `0` (unlimited) |
| `ApplicationIntent` | `ReadWrite` |
| `MultiSubnetFailover` | `false` |
| `MaxReplicas` | `1` |

The connect timeout is short on purpose: when the pool is exhausted, a request waits at most this long for a connection and then fails with a 503, instead of queueing for 15 seconds while more requests pile up. Raise it (for example to 30) for an Azure SQL serverless database that resumes on connect.

Identical read and write settings produce the same connection string and therefore share one SqlClient pool; differing strings (including a different `ApplicationIntent`) produce separate pools.

## Fixed Settings

The builder always sets these; they are not configurable:

| Setting | Value | Why |
| --- | --- | --- |
| `MultipleActiveResultSets` | `false` | No command ever shares its connection (`IDapperTransactionManager.EnterCommand`) and Dapper buffers results, so MARS has no use. It is off for that reason, not for speed: a local measurement showed only a few percent difference. |
| `PoolBlockingPeriod` | `NeverBlock` | With the default (`Auto`, on-premises servers), one failed open makes every open fail at once for 5 seconds, doubling up to 60. Under load one network blip becomes thousands of errors. |
| `ApplicationName` | `AppSettings:ApplicationName` | Identifies the service's sessions; migrations add `-migrations`. |
| `PersistSecurityInfo` | `false` | The password is never readable from an open connection. |

## Read Committed Snapshot

GSS requires `READ_COMMITTED_SNAPSHOT` (RCSI) on its database. With it, the default Read Committed isolation reads row versions, so readers never block writers and writers never block readers. Without it, every read takes shared locks and, under load, queues behind writes and deadlocks with them.

The API never turns it on, because that needs `ALTER DATABASE` and exclusive access. A DBA runs once, in a quiet window (it rolls back other sessions' open transactions):

```sql
ALTER DATABASE [gss] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
```

`DatabaseConnectionValidationHostedService` checks it at startup. When it is off, startup fails in `QA`, `UAT` and `Production`, naming the statement, and logs a warning in `Development` and `Testing`. Compose's `sqlserver-init` service and the integration-test fixtures turn it on for their databases.

## Compatibility Level

The data layer needs database compatibility level 130 (SQL Server 2016) or higher: every batch write uses `OPENJSON`, and every integer `IN` list of 10 or more items uses `STRING_SPLIT`. Below 130 both fail with error 208 on every such request. `DatabaseConnectionValidationHostedService` reads `compatibility_level` at startup and fails startup in every environment when it is below 130, naming the `ALTER DATABASE ... SET COMPATIBILITY_LEVEL = 130` a DBA runs after testing the workload (the level changes optimizer behavior).

## Opening Connections

Every request-path open (repository reads and writes, Unit of Work, idempotency cleanup) goes through `DatabaseConnections.OpenAsync`:

- **Pool wait timeout → 503.** SqlClient reports "the timeout period elapsed prior to obtaining a connection from the pool" as a plain `InvalidOperationException`. It is rethrown as `DatabaseException(DatabaseFailure.Timeout)`, a 503 at Error, never a 500.
- **Open circuit during an outage.** After 5 consecutive opens fail because the server is unreachable or does not accept the login in time, the per-server `DatabaseOpenCircuit` fails opens at once (`DatabaseException(Unavailable)`, 503) for 5 seconds, then lets them through again; one success closes it. Without it, with `PoolBlockingPeriod=NeverBlock`, every request during an outage waits the full connect timeout. Pool waits never count, because they mean overload, not an outage.
- **Health checks** use `IHealthCheckConnectionFactory`, a pool of their own (application name suffixed `-health`, at most 2 connections, connect timeout at most 3 s), and bypass the circuit, so readiness reflects the server and never the request pool's load.

SqlClient implements `BeginTransactionAsync`, `CommitAsync` and `RollbackAsync` with the synchronous base-class fallback, so each blocks a thread-pool thread for a round trip. `DapperConnectionFactory` raises the thread-pool minimum to the processor count plus the write `MaxPoolSize` (`ThreadPoolHeadroom`), so a slow server cannot starve request handling while the pool injects threads.

## Pool Capacity

Size pools from concurrency, not request rate. By Little's law, busy connections are requests per second times the seconds each request holds a connection: 1000 requests/s holding a connection for 5 ms keep about 5 connections busy across all pods. The default of 20 per pod leaves room for bursts and slower queries; a larger pool only helps when measurement shows requests waiting for a connection.

Configure `MaxReplicas` from the worst simultaneous deployment, not a single local pod. Startup compares the pools every pod may open with the further user connections the server accepts (its `user connections` setting, 32,767 when unset, minus the user sessions open now) and logs a warning when they exceed it. Counting the server's sessions needs `VIEW SERVER STATE`; without it the check is skipped with an Information log. It never shrinks pools or fails startup.

SQL Server is rarely limited by connection count. Idle pooled connections cost little memory; what limits throughput is worker threads and locks held by running requests. Short transactions, RCSI and indexed queries matter more than pool size.

## Security

`SslMode` uses the libpq names (case-insensitive):

| `SslMode` | `Encrypt` | Server certificate |
| --- | --- | --- |
| blank, `VerifyFull`, `VerifyCA` | `Mandatory` | Validated (SqlClient's own default) |
| `Require` | `Mandatory` | Trusted without validation |
| `Prefer`, `Allow`, `Disable` | `Optional` | Trusted; only the login (always) and what the server forces are encrypted |

- Production uses blank or `VerifyFull` with a certificate the pods trust. `Require` is for development servers with self-signed certificates (Compose sets it); it does not protect against a man in the middle.
- Store real passwords in environment variables or a secret manager, never tracked JSON.
- Give the application only the database/schema permissions it needs. Migrations need DDL rights on `dbo` (where every table lives); neither the API nor migrations need `CREATE DATABASE` or `ALTER DATABASE`.
- Keep parameter logging disabled; connection strings and SQL parameters may contain sensitive data.
- Do not log passwords or full connection strings on validation failures.

## Troubleshooting and Monitoring

### Pool metrics

SqlClient publishes no OpenTelemetry meter, only EventCounters on `Microsoft.Data.SqlClient.EventSource`. `DatabaseMetrics` listens to them in process (every 5 seconds, at `EventLevel.Critical`: an empty keyword mask means every keyword, so `Informational` would also switch on SqlClient's trace, measured at about 137 events and 60 KB allocated per query; `DatabaseMetricsIntegrationTests` guards it) and republishes them on the `GSS.Database` meter, which `OpenTelemetryOptions:Meters` exports. SqlClient's counters are process totals over every pool (request, health-check and migration pools).

| Instrument | Type | Meaning | Watch for |
| --- | --- | --- | --- |
| `db.client.connection.count` (`db.client.connection.state` = `used` / `idle`) | gauge | Pooled connections in use and idle | `used` staying at `MaxPoolSize` × pools: the pool is the bottleneck |
| `db.client.connection.wait_time` | histogram, s | Time each request-path open took: a pool wait, or a new connection's login | p99 near the connect `Timeout` |
| `db.client.connection.timeouts` | counter | Pool waits that ran out (503) | any increase |
| `gss.db.client.connection.circuit_openings` / `circuit_rejections` | counter | The open circuit tripping, and opens it failed at once | any increase: the server is unreachable |
| `sqlclient.connections.hard_connects` / `hard_disconnects` | counter | Physical logins and closes | rising under steady load: pool churn (`ConnectionLifetime` too short, connections broken) |
| `sqlclient.connections.reclaimed` | counter | Connections the garbage collector reclaimed | any increase: a code path does not dispose its connection |
| `sqlclient.connections.pooled`, `non_pooled`, `stasis`, `active_hard`, `sqlclient.pools.active` | gauge | Pool inventory | `stasis` growing: transactions left open |

The first three follow the OpenTelemetry database client conventions; `wait_time`, `timeouts` and the circuit counters come from `DatabaseConnections`, so they cover request-path opens only.

Inspect the service's sessions with the dynamic management views, filtered by `program_name` (the `ApplicationName`):

```sql
SELECT s.session_id, s.status, r.wait_type, r.blocking_session_id, r.total_elapsed_time
FROM sys.dm_exec_sessions AS s
LEFT JOIN sys.dm_exec_requests AS r ON r.session_id = s.session_id
WHERE s.program_name = N'<ApplicationName>';
```

For pool waits that run out (503s logged at Error with a `DatabaseException` "No pooled database connection became free within the connect timeout", raised by `DatabaseConnections.OpenAsync`), first look for long or blocked queries, transactions held across slow work, replica count, and whether read and write settings create two pools. Increase `MaxPoolSize` only if pods × pools still fit the server's limit.

Behind an Availability Group listener, set `MultiSubnetFailover=true` on both sides, set `ApplicationIntent=ReadOnly` on `Read` to route reads to a readable secondary, and consider `ConnectionLifetime` (for example 300) so pools rebalance after a failover.

The API validates read and write connectivity before migrations. Readiness includes both connection checks; liveness deliberately does not depend on the database.

## References

- [SqlConnectionStringBuilder](https://learn.microsoft.com/en-us/dotnet/api/microsoft.data.sqlclient.sqlconnectionstringbuilder)
- [SQL Server connection pooling](https://learn.microsoft.com/en-us/sql/connect/ado-net/sql-server-connection-pooling)
- [Read committed snapshot isolation](https://learn.microsoft.com/en-us/sql/t-sql/statements/alter-database-transact-sql-set-options#read_committed_snapshot--on--off-)
- [Health checks](../architecture/health-checks.md)
