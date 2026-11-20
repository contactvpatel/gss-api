namespace GSS.Core.Exceptions;

/// <summary>
/// What kind of database failure an exception is, independent of the provider. Infrastructure classifies provider
/// exceptions (<see cref="Interfaces.IDatabaseErrorClassifier"/>); the Api maps the kind to a status code.
/// </summary>
public enum DatabaseFailure
{
    /// <summary>The database could not be reached or the connection broke (network, login, failover): 503.</summary>
    Unavailable = 0,

    /// <summary>A command or connection attempt ran out of time: 503.</summary>
    Timeout = 1,

    /// <summary>A unique index or key rejected the write (two requests raced): 409.</summary>
    UniqueViolation = 2,

    /// <summary>
    /// The request lost to a concurrent one: a deadlock victim or snapshot update conflict (the server rolled the
    /// transaction back) or a lock timeout (the server aborted only the statement; the request's Unit of Work then
    /// rolls back). The client can retry: 409.
    /// </summary>
    ConcurrencyConflict = 3,

    /// <summary>
    /// The server is short of a resource (memory, memory grant, lock resources) or throttled the request (Azure SQL
    /// resource limits): 503, not paged on.
    /// </summary>
    Overloaded = 4
}
