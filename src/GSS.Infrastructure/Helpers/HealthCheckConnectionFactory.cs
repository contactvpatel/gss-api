using System.Data.Common;
using GSS.Infrastructure.Interfaces;
using GSS.Util.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Helpers;

/// <summary>
/// <see cref="IHealthCheckConnectionFactory"/>: the validated <c>DbConnectionSettings</c> with a separate SqlClient pool
/// (pools are per connection string; the application name ends in <see cref="ApplicationNameSuffix"/>), at most
/// <see cref="MaxPoolSize"/> connections and a short connect timeout, so a probe answers within its own deadline.
/// </summary>
public sealed class HealthCheckConnectionFactory : IHealthCheckConnectionFactory
{
    /// <summary>Appended to the application name, which also makes the pool separate and the sessions recognizable.</summary>
    public const string ApplicationNameSuffix = "-health";

    /// <summary>One connection per concurrent probe of a side; probe results are cached, so 2 is plenty.</summary>
    public const int MaxPoolSize = 2;

    /// <summary>Upper bound of the probe's connect timeout in seconds (the configured one if shorter).</summary>
    public const int MaxConnectTimeoutSeconds = 3;

    private readonly string _readConnectionString;
    private readonly string _writeConnectionString;

    /// <summary>Builds the probe connection strings from the validated settings.</summary>
    public HealthCheckConnectionFactory(IOptions<DbConnectionModel> settings, IOptions<AppSettingModel> appSettings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(appSettings);
        _readConnectionString = Build(settings.Value.Read, appSettings.Value.ApplicationName);
        _writeConnectionString = Build(settings.Value.Write, appSettings.Value.ApplicationName);
    }

    /// <inheritdoc />
    public DbConnection CreateReadConnection()
    {
        return new SqlConnection(_readConnectionString);
    }

    /// <inheritdoc />
    public DbConnection CreateWriteConnection()
    {
        return new SqlConnection(_writeConnectionString);
    }

    private static string Build(ConnectionModel connection, string applicationName)
    {
        var builder = new SqlConnectionStringBuilder(DatabaseConnectionStrings.Create(connection, applicationName + ApplicationNameSuffix))
        {
            MinPoolSize = 0,
            MaxPoolSize = MaxPoolSize
        };
        builder.ConnectTimeout = builder.ConnectTimeout is > 0 and < MaxConnectTimeoutSeconds ? builder.ConnectTimeout : MaxConnectTimeoutSeconds;
        return builder.ConnectionString;
    }
}
