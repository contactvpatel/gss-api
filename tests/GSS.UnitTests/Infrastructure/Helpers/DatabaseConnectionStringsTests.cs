using FluentAssertions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>
/// Unit tests for DatabaseConnectionStrings (SQL Server).
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class DatabaseConnectionStringsTests
{
    #region Create Tests

    [Fact]
    public void Create_NullModel_ThrowsArgumentNullException()
    {
        Action act = () => DatabaseConnectionStrings.Create(null!, "TestApp");
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Create_ValidModel_ReturnsSqlServerConnectionString()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "localhost",
            DatabaseName = "testdb",
            UserId = "sa",
            Password = "pass",
            Port = "1433"
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "TestApp");

        // Assert
        result.Should().Contain("Data Source=localhost,1433");
        result.Should().Contain("Initial Catalog=testdb");
        result.Should().Contain("User ID=sa");
        result.Should().Contain("Password=pass");
        result.Should().Contain("Application Name=TestApp");
    }

    [Fact]
    public void Create_WithoutPort_UsesHostOnly()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "dbserver",
            DatabaseName = "testdb",
            UserId = "user",
            Password = "pass",
            Port = ""
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "TestApp");

        // Assert
        result.Should().Contain("Data Source=dbserver;");
        result.Should().NotContain(",");
    }

    [Fact]
    public void Create_WithCustomPoolSize_UsesProvidedValues()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "localhost",
            DatabaseName = "testdb",
            UserId = "user",
            Password = "pass",
            MaxPoolSize = 50,
            MinPoolSize = 10
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "TestApp");

        // Assert
        result.Should().Contain("Max Pool Size=50");
        result.Should().Contain("Min Pool Size=10");
    }

    [Fact]
    public void Create_WithDefaultPoolSize_UsesDefaultMaxAndMin()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "localhost",
            DatabaseName = "testdb",
            UserId = "user",
            Password = "pass"
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "TestApp");

        // Assert
        result.Should().Contain($"Max Pool Size={DatabaseConnectionStrings.DefaultMaxPoolSize}");
        result.Should().Contain($"Min Pool Size={DatabaseConnectionStrings.DefaultMinPoolSize}");
    }

    /// <summary>
    /// Blank encrypts and validates the certificate (SqlClient's default; never silently plaintext). Require encrypts
    /// and trusts a self-signed certificate. Prefer/Allow/Disable encrypt only the login and what the server forces.
    /// </summary>
    [Theory]
    [InlineData(null, true, false)]
    [InlineData("", true, false)]
    [InlineData("VerifyFull", true, false)]
    [InlineData("VERIFYCA", true, false)]
    [InlineData("require", true, true)]
    [InlineData("Prefer", false, true)]
    [InlineData("ALLOW", false, true)]
    [InlineData("Disable", false, true)]
    public void Create_SslMode_SetsEncryptAndCertificateValidation(string? sslMode, bool mandatory, bool trustServerCertificate)
    {
        var builder = Build(new ConnectionModel { Host = "localhost", DatabaseName = "testdb", UserId = "user", Password = "pass", SslMode = sslMode });

        builder.Encrypt.Should().Be(mandatory ? SqlConnectionEncryptOption.Mandatory : SqlConnectionEncryptOption.Optional);
        builder.TrustServerCertificate.Should().Be(trustServerCertificate);
    }

    [Fact]
    public void Create_Defaults_AreTunedForLoad()
    {
        var builder = Build(new ConnectionModel { Host = "localhost", DatabaseName = "testdb", UserId = "user", Password = "pass" });

        builder.MultipleActiveResultSets.Should().BeFalse("nothing shares a connection, so MARS has no use");
        builder.PoolBlockingPeriod.Should().Be(PoolBlockingPeriod.NeverBlock, "one failed open must not fail every open for seconds");
        builder.ConnectTimeout.Should().Be(DatabaseConnectionStrings.DefaultConnectTimeout, "it also bounds the wait for a pooled connection");
        builder.CommandTimeout.Should().Be(DatabaseConnectionStrings.DefaultCommandTimeout);
        builder.LoadBalanceTimeout.Should().Be(0);
        builder.ApplicationIntent.Should().Be(ApplicationIntent.ReadWrite);
        builder.MultiSubnetFailover.Should().BeFalse();
        builder.Pooling.Should().BeTrue();
    }

    [Fact]
    public void Create_AvailabilityGroupSettings_AreApplied()
    {
        var builder = Build(new ConnectionModel
        {
            Host = "ag-listener",
            DatabaseName = "testdb",
            UserId = "user",
            Password = "pass",
            ApplicationIntent = "readonly",
            MultiSubnetFailover = true,
            ConnectionLifetime = 300
        });

        builder.ApplicationIntent.Should().Be(ApplicationIntent.ReadOnly);
        builder.MultiSubnetFailover.Should().BeTrue();
        builder.LoadBalanceTimeout.Should().Be(300);
    }

    [Fact]
    public void Create_WithCustomTimeouts_UsesProvidedValues()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "localhost",
            DatabaseName = "testdb",
            UserId = "user",
            Password = "pass",
            CommandTimeout = 60,
            Timeout = 30
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "TestApp");

        // Assert
        result.Should().Contain("Command Timeout=60");
        result.Should().Contain("Connect Timeout=30");
    }

    [Fact]
    public void Create_AlwaysSetsNeverPersistSecurityInfo()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "localhost",
            DatabaseName = "testdb",
            UserId = "user",
            Password = "pass"
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "TestApp");

        // Assert
        result.Should().Contain("Persist Security Info=False");
    }

    [Fact]
    public void Create_ParsesConnectionStringCorrectly()
    {
        // Arrange
        var model = new ConnectionModel
        {
            Host = "server.example.com",
            Port = "1433",
            DatabaseName = "mydb",
            UserId = "sa",
            Password = "P@ssw0rd",
            CommandTimeout = 45,
            Timeout = 20
        };

        // Act
        string result = DatabaseConnectionStrings.Create(model, "MyApp");

        // Assert - parse it to ensure it's valid SQL Server format
        var builder = new SqlConnectionStringBuilder(result);
        builder.DataSource.Should().Be("server.example.com,1433");
        builder.InitialCatalog.Should().Be("mydb");
        builder.UserID.Should().Be("sa");
        builder.Password.Should().Be("P@ssw0rd");
        builder.ApplicationName.Should().Be("MyApp");
        builder.CommandTimeout.Should().Be(45);
        builder.ConnectTimeout.Should().Be(20);
    }

    [Fact]
    public void Create_NamedInstanceWithoutPort_LeavesThePortToSqlBrowser()
    {
        var builder = Build(new ConnectionModel { Host = @"dbserver\SALES", DatabaseName = "testdb", UserId = "user", Password = "pass" });

        builder.DataSource.Should().Be(@"dbserver\SALES");
    }

    [Fact]
    public void Create_HostNameInCertificate_KeepsValidationForAnIpOrAlias()
    {
        var builder = Build(new ConnectionModel { Host = "10.0.0.5", DatabaseName = "testdb", UserId = "user", Password = "pass", HostNameInCertificate = "sql.corp.example" });

        builder.HostNameInCertificate.Should().Be("sql.corp.example");
        builder.TrustServerCertificate.Should().BeFalse();
        builder.Encrypt.Should().Be(SqlConnectionEncryptOption.Mandatory);
    }

    private static SqlConnectionStringBuilder Build(ConnectionModel model)
    {
        return new SqlConnectionStringBuilder(DatabaseConnectionStrings.Create(model, "TestApp"));
    }

    #endregion
}
