using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Repositories;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Repositories;

/// <summary>
/// How SurveyResponseRepository reads sp_getapplock's result.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyResponseLockResultTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EnsureLockGranted_ForAGrantedLock_DoesNothing(int result)
    {
        Action act = () => SurveyResponseRepository.EnsureLockGranted(result);

        act.Should().NotThrow();
    }

    [Fact]
    public void EnsureLockGranted_ForATimeout_ThrowsADatabaseTimeout_SoTheApiAnswers503()
    {
        Action act = () => SurveyResponseRepository.EnsureLockGranted(-1);

        act.Should().Throw<DatabaseException>().Which.Failure.Should().Be(DatabaseFailure.Timeout);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(-3)]
    [InlineData(-999)]
    public void EnsureLockGranted_ForAnyOtherRefusal_StillThrowsInvalidOperation(int result)
    {
        Action act = () => SurveyResponseRepository.EnsureLockGranted(result);

        act.Should().Throw<InvalidOperationException>();
    }
}
