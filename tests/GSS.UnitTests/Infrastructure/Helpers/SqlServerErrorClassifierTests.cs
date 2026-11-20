using System.Data.Common;
using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Helpers;

/// <summary>
/// SQL Server error numbers to provider-neutral failure kinds. SqlClient never sets DbException.SqlState, so these
/// run on real SqlExceptions.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SqlServerErrorClassifierTests
{
    private readonly SqlServerErrorClassifier _classifier = new();

    [Fact]
    public void SqlException_NeverHasASqlState()
    {
        // The reason every mapping below uses the error number.
        SqlExceptions.Create(SqlServerErrors.UniqueConstraintViolation).SqlState.Should().BeNull();
    }

    [Theory]
    [InlineData(2627, DatabaseFailure.UniqueViolation)]
    [InlineData(2601, DatabaseFailure.UniqueViolation)]
    [InlineData(1205, DatabaseFailure.ConcurrencyConflict)]
    [InlineData(3960, DatabaseFailure.ConcurrencyConflict)]
    [InlineData(1222, DatabaseFailure.ConcurrencyConflict)]
    [InlineData(-2, DatabaseFailure.Timeout)]
    [InlineData(53, DatabaseFailure.Unavailable)]
    [InlineData(10054, DatabaseFailure.Unavailable)]
    [InlineData(4060, DatabaseFailure.Unavailable)]
    [InlineData(18456, DatabaseFailure.Unavailable)]
    [InlineData(40613, DatabaseFailure.Unavailable)]
    [InlineData(983, DatabaseFailure.Unavailable)]
    [InlineData(701, DatabaseFailure.Overloaded)]
    [InlineData(8645, DatabaseFailure.Overloaded)]
    [InlineData(8651, DatabaseFailure.Overloaded)]
    [InlineData(1204, DatabaseFailure.Overloaded)]
    [InlineData(40501, DatabaseFailure.Overloaded)]
    [InlineData(10928, DatabaseFailure.Overloaded)]
    [InlineData(10929, DatabaseFailure.Overloaded)]
    public void Classify_KnownNumber_ReturnsItsKind(int number, DatabaseFailure expected)
    {
        _classifier.Classify(SqlExceptions.Create(number)).Should().Be(expected);
    }

    [Theory]
    [InlineData(102)] // syntax error: a bug
    [InlineData(208)] // invalid object name: a bug
    [InlineData(547)] // FK/CHECK constraint: the service should have checked
    [InlineData(8152)] // string would be truncated
    public void Classify_ServerErrorThatIsABug_ReturnsNull(int number)
    {
        _classifier.Classify(SqlExceptions.Create(number)).Should().BeNull();
    }

    [Fact]
    public void Classify_FatalSeverity_IsUnavailable()
    {
        // Severity 20+ closes the connection, whatever the number.
        _classifier.Classify(SqlExceptions.Create(50000, severity: 20)).Should().Be(DatabaseFailure.Unavailable);
    }

    [Fact]
    public void Classify_WrappedSqlException_IsFoundInTheChain()
    {
        var exception = new InvalidOperationException("Write failed", new AggregateException(SqlExceptions.Create(2627)));

        _classifier.Classify(exception).Should().Be(DatabaseFailure.UniqueViolation);
    }

    [Fact]
    public void Classify_LaterErrorOfTheException_IsUsedWhenTheFirstHasNoKind()
    {
        // e.g. "statement terminated" (3621) after the unique violation
        var exception = SqlExceptions.Create([(3621, 16), (2627, 14)]);

        _classifier.Classify(exception).Should().Be(DatabaseFailure.UniqueViolation);
    }

    [Fact]
    public void Classify_NoDatabaseException_ReturnsNull()
    {
        _classifier.Classify(new InvalidOperationException("connection to database 'x' failed")).Should().BeNull();
    }

    [Fact]
    public void Classify_OtherProvidersDbException_ReturnsNull()
    {
        _classifier.Classify(new OtherDbException()).Should().BeNull();
    }

    [Theory]
    [InlineData(1205, true)]
    [InlineData(3960, true)]
    [InlineData(1222, false)] // lock timeout aborts only the statement, not the transaction
    [InlineData(2627, false)]
    public void IsRetryableTransactionFailure_OnlyForRolledBackTransactions(int number, bool expected)
    {
        SqlServerErrors.IsRetryableTransactionFailure(SqlExceptions.Create(number)).Should().Be(expected);
    }

    [Fact]
    public void IsDatabaseMissing_CannotOpenDatabase()
    {
        // SQL Server reports a missing database as 4060 followed by the login failure 18456.
        SqlServerErrors.IsDatabaseMissing(SqlExceptions.Create([(4060, 11), (18456, 14)])).Should().BeTrue();
        SqlServerErrors.IsDatabaseMissing(SqlExceptions.Create(18456)).Should().BeFalse();
        SqlServerErrors.IsDatabaseMissing(new OtherDbException()).Should().BeFalse();
    }

    private sealed class OtherDbException() : DbException("other provider");
}
