using System.Data.Common;
using GSS.Infrastructure.Interfaces;
using Microsoft.Data.SqlClient;

namespace GSS.IntegrationTests.Fixtures;

/// <summary>
/// Delegates to the real request and health-check connection factories; once <see cref="FailReads"/> is set, read
/// connections of both point at a closed port, as in a real outage. Lets a test simulate a database outage after
/// startup validation and migrations have passed.
/// </summary>
public sealed class SwitchableConnectionFactory(IDapperConnectionFactory inner, IHealthCheckConnectionFactory health)
    : IDapperConnectionFactory, IHealthCheckConnectionFactory, IDisposable
{
    /// <summary>Password in the failing connection string; must never appear in a health response.</summary>
    public const string SecretPassword = "must-not-leak";

    /// <summary>When true, <see cref="CreateReadConnection"/> returns a connection that cannot open.</summary>
    public bool FailReads { get; set; }

    /// <inheritdoc />
    public DbConnection CreateReadConnection()
    {
        return FailReads ? Unreachable() : inner.CreateReadConnection();
    }

    /// <inheritdoc />
    public DbConnection CreateWriteConnection()
    {
        return inner.CreateWriteConnection();
    }

    /// <inheritdoc />
    DbConnection IHealthCheckConnectionFactory.CreateReadConnection()
    {
        return FailReads ? Unreachable() : health.CreateReadConnection();
    }

    /// <inheritdoc />
    DbConnection IHealthCheckConnectionFactory.CreateWriteConnection()
    {
        return health.CreateWriteConnection();
    }

    private static SqlConnection Unreachable()
    {
        return new SqlConnection($"Server=127.0.0.1,1;Database=gss_test;User ID=sa;Password={SecretPassword};Connect Timeout=2");
    }

    /// <summary>Disposes the wrapped factory (and its data sources).</summary>
    public void Dispose()
    {
        (inner as IDisposable)?.Dispose();
    }
}
