using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using Microsoft.Data.SqlClient;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// <see cref="IDatabaseErrorClassifier"/> for SQL Server: the first <see cref="DatabaseException"/> (already classified
/// by Infrastructure, e.g. an exhausted pool) or <see cref="SqlException"/> (by error number) in the chain.
/// </summary>
public sealed class SqlServerErrorClassifier : IDatabaseErrorClassifier
{
    /// <inheritdoc />
    public DatabaseFailure? Classify(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current is DatabaseException classified)
            {
                return classified.Failure;
            }

            if (current is SqlException sql)
            {
                return SqlServerErrors.Classify(sql);
            }
        }

        return null;
    }
}
