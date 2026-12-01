using FluentAssertions;
using GSS.Business.Models;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Models;

/// <summary>
/// The launch service serves a launch only to the endpoints of its source, so the legacy entry's anonymous routes never
/// answer a host launch and retiring them leaves host launches alone.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyLaunchAccessTests
{
    [Theory]
    [InlineData(SurveyLaunchSources.LegacyUrl, SurveyLaunchSources.LegacyUrl, true)]
    [InlineData(SurveyLaunchSources.LegacyUrl, SurveyLaunchSources.HostApi, false)]
    [InlineData(SurveyLaunchSources.HostApi, SurveyLaunchSources.LegacyUrl, false)]
    public void Allows_OnlyLaunchesOfItsSource(string access, string launchSource, bool allowed)
    {
        new SurveyLaunchAccess(access).Allows(Launch(launchSource, userId: 5)).Should().Be(allowed);
    }

    [Fact]
    public void Allows_WithAUser_OnlyThatUsersLaunches()
    {
        var access = new SurveyLaunchAccess(SurveyLaunchSources.HostApi, UserId: 5);

        access.Allows(Launch(SurveyLaunchSources.HostApi, userId: 5)).Should().BeTrue();
        access.Allows(Launch(SurveyLaunchSources.HostApi, userId: 6)).Should().BeFalse();
    }

    private static SurveyLaunchRecord Launch(string source, int userId)
    {
        return new SurveyLaunchRecord { Source = source, UserId = userId, LaunchKey = Guid.NewGuid(), SurveyId = 1 };
    }
}
