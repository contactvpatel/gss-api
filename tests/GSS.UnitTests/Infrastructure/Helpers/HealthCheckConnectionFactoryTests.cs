using FluentAssertions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>Health probes use a pool of their own, so an exhausted request pool never fails readiness.</summary>
[Trait("Category", TestCategories.Unit)]
public class HealthCheckConnectionFactoryTests
{
    [Fact]
    public void Connections_UseASmallSeparatePool_WithAShortTimeout()
    {
        ConnectionModel connection = new() { Host = "db", DatabaseName = "gss", UserId = "app", Password = "p", Timeout = 15, MaxPoolSize = 50 };
        var settings = Options.Create(new DbConnectionModel { Read = connection, Write = connection });
        var app = Options.Create(new AppSettingModel { ApplicationName = "gss-api" });

        using var probe = (SqlConnection)new HealthCheckConnectionFactory(settings, app).CreateReadConnection();
        using var request = (SqlConnection)new DapperConnectionFactory(settings, app, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance).CreateReadConnection();

        SqlConnectionStringBuilder builder = new(probe.ConnectionString);
        builder.ApplicationName.Should().Be("gss-api-health");
        builder.MaxPoolSize.Should().Be(HealthCheckConnectionFactory.MaxPoolSize);
        builder.MinPoolSize.Should().Be(0);
        builder.ConnectTimeout.Should().Be(HealthCheckConnectionFactory.MaxConnectTimeoutSeconds);
        probe.ConnectionString.Should().NotBe(request.ConnectionString, "SqlClient pools per connection string");
    }
}
