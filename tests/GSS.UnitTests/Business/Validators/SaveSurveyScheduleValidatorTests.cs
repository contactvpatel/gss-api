using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SaveSurveyScheduleValidatorTests
{
    private readonly SaveSurveyScheduleDtoValidator _validator = new();

    private static SaveSurveyScheduleDto Valid()
    {
        return new SaveSurveyScheduleDto
        {
            GeoLevelId = 2,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 1, 2),
            SurveyFrequencyTypeId = 51
        };
    }

    [Fact]
    public void Valid_Passes()
    {
        _validator.Validate(Valid()).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("2026-01-01")]
    [InlineData("2025-12-31")]
    public void EndNotAfterStart_Fails(string end)
    {
        var result = _validator.Validate(Valid() with { EndDate = DateOnly.Parse(end, System.Globalization.CultureInfo.InvariantCulture) });

        result.Errors.Select(e => e.ErrorMessage).Should().Equal("Start date must be before end date.");
    }

    [Theory]
    [InlineData("0026-01-01")]
    [InlineData("1899-12-31")]
    public void StartBefore1900_Fails(string start)
    {
        var result = _validator.Validate(
            Valid() with { StartDate = DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture) });

        result.Errors.Select(e => e.ErrorMessage).Should().Equal("Start date must be 1900-01-01 or later.");
    }

    [Fact]
    public void StartOn1900_Passes()
    {
        _validator.Validate(Valid() with { StartDate = new DateOnly(1900, 1, 1) }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void EmptyRequest_NamesEveryMissingValue()
    {
        var result = _validator.Validate(new SaveSurveyScheduleDto());

        result.Errors.Select(e => e.ErrorMessage).Should().BeEquivalentTo(
            "Geo level is required.", "Start date is required.", "End date is required.", "Frequency is required.");
    }
}
