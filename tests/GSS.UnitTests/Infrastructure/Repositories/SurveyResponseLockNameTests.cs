using FluentAssertions;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Repositories;

/// <summary>
/// Two saves that would find the same response must wait for each other, or both insert one.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyResponseLockNameTests
{
    private static readonly Guid App = Guid.Parse("E4E2E4C7-856E-4881-8C1C-4F90CB01DEDA");

    [Fact]
    public void OnlyAnEventOrAnOccurrence_NamesAResponse()
    {
        new SurveyResponseLookup(7, App, null, null, null).NamesAResponse.Should().BeFalse();
        // A person alone names nothing: the lookup uses it only with an event.
        new SurveyResponseLookup(7, App, null, null, 11).NamesAResponse.Should().BeFalse();
        new SurveyResponseLookup(7, App, 5, null, null).NamesAResponse.Should().BeTrue();
        new SurveyResponseLookup(7, App, null, 3, null).NamesAResponse.Should().BeTrue();
    }

    [Fact]
    public void WithoutAnEvent_ThePersonIsIgnored_AsTheLookupIgnoresIt()
    {
        new SurveyResponseLookup(7, App, null, null, 11).LockName()
            .Should().Be(new SurveyResponseLookup(7, App, null, null, 12).LockName());
    }

    [Fact]
    public void WithAnEvent_ThePersonSeparatesTheLocks()
    {
        new SurveyResponseLookup(7, App, 5, null, 11).LockName()
            .Should().NotBe(new SurveyResponseLookup(7, App, 5, null, 12).LockName());
    }

    [Fact]
    public void SurveyApplicationEventAndOccurrence_SeparateTheLocks()
    {
        string name = new SurveyResponseLookup(7, App, 5, 3, null).LockName();

        new[]
        {
            new SurveyResponseLookup(8, App, 5, 3, null),
            new SurveyResponseLookup(7, Guid.NewGuid(), 5, 3, null),
            new SurveyResponseLookup(7, App, 6, 3, null),
            new SurveyResponseLookup(7, App, 5, 4, null)
        }.Select(l => l.LockName()).Should().NotContain(name);
        name.Length.Should().BeLessThanOrEqualTo(255);
    }
}
