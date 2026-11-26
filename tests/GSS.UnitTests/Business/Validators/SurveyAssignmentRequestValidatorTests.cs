using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SurveyAssignmentRequestValidatorTests
{
    private readonly SurveyAssignmentRequestDtoValidator _validator = new();

    [Fact]
    public void TwoMonths_Pass()
    {
        Errors("2025-12", "2026-01").Should().BeEmpty();
    }

    [Fact]
    public void NoPeriods_OrNull_Fails()
    {
        Errors().Should().Equal("Pick at least one period.");
        _validator.Validate(new SurveyAssignmentRequestDto { Periods = null! }).Errors.Select(e => e.ErrorMessage)
            .Should().Equal("Pick at least one period.");
    }

    [Fact]
    public void MoreThan1000_Fails()
    {
        string[] periods = [.. Enumerable.Range(0, 1001).Select(i => $"{2000 + (i / 12)}-{(i % 12) + 1:D2}")];

        Errors(periods).Should().Equal("At most 1000 periods.");
    }

    [Theory]
    [InlineData("2025-13")]
    [InlineData("2025-00")]
    [InlineData("2025-1")]
    [InlineData("Oct 2025")]
    [InlineData("2025-10-01")]
    [InlineData("2025-10\n")]
    [InlineData("")]
    [InlineData(null)]
    public void NotAMonth_Fails(string? period)
    {
        Errors(period!).Should().Equal("Periods must be months written yyyy-MM.");
    }

    [Fact]
    public void Repeats_Fail()
    {
        Errors("2025-12", "2025-12").Should().Equal("Periods must be distinct.");
    }

    private IEnumerable<string> Errors(params string[] periods)
    {
        return _validator.Validate(new SurveyAssignmentRequestDto { Periods = periods }).Errors.Select(e => e.ErrorMessage);
    }
}
