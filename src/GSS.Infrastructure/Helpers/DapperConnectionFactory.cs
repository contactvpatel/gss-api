using System.Data.Common;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// Creates SQL Client read and write connections from connection strings. Connections are created on-demand from the string
/// built by <see cref="DatabaseConnectionStrings.Create"/>; pooling is managed by SqlClient internally.
/// Connections never expose the password in <see cref="DbConnection.ConnectionString"/>.
/// </summary>
public sealed class DapperConnectionFactory : IDapperConnectionFactory
{
    private readonly string _readConnectionString;
    private readonly string _writeConnectionString;
    private readonly ILogger<DapperConnectionFactory> _logger;

    /// <summary>
    /// Builds the connection strings from the validated <c>DbConnectionSettings</c>.
    /// </summary>
    public DapperConnectionFactory(IOptions<DbConnectionModel> settings, IOptions<AppSettingModel> appSettings, ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(appSettings);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _logger = loggerFactory.CreateLogger<DapperConnectionFactory>();
        _readConnectionString = DatabaseConnectionStrings.Create(settings.Value.Read, appSettings.Value.ApplicationName);
        _writeConnectionString = DatabaseConnectionStrings.Create(settings.Value.Write, appSettings.Value.ApplicationName);

        // Unit of Work begin/commit/rollback block a thread each in SqlClient: room for one per write connection.
        ThreadPoolHeadroom.Ensure(settings.Value.Write.MaxPoolSize ?? DatabaseConnectionStrings.DefaultMaxPoolSize);
    }

    /// <inheritdoc />
    public DbConnection CreateReadConnection()
    {
        _logger.CreatedReadConnection();
        return new SqlConnection(_readConnectionString);
    }

    /// <inheritdoc />
    public DbConnection CreateWriteConnection()
    {
        _logger.CreatedWriteConnection();
        return new SqlConnection(_writeConnectionString);
    }
}
