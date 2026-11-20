using System.Data.Common;

namespace GSS.Infrastructure.Interfaces;

/// <summary>
/// Creates connections for the database health checks from a pool of their own, so a request pool exhausted under
/// load never fails the readiness probe (which would take the pod out of rotation and push its load onto the others).
/// </summary>
public interface IHealthCheckConnectionFactory
{
    /// <summary>New connection to the read database, from the health-check pool.</summary>
    DbConnection CreateReadConnection();

    /// <summary>New connection to the write database, from the health-check pool.</summary>
    DbConnection CreateWriteConnection();
}
