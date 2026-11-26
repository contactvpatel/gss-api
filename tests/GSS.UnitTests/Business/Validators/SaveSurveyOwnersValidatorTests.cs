using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SaveSurveyOwnersValidatorTests
{
    private readonly SaveSurveyOwnersDtoValidator _validator = new();

    [Fact]
    public void Valid_Passes_UpToTheMostSecondaries()
    {
        _validator.Validate(Request(1, [.. Enumerable.Range(2, 999)])).IsValid.Should().BeTrue();
    }

    [Fact]
    public void PrimaryMissing_Fails()
    {
        Messages(Request(0, 2)).Should().Equal("Primary owner is required.");
    }

    [Fact]
    public void NoSecondaries_Fails()
    {
        Messages(Request(1)).Should().Equal("At least one secondary owner is required.");
        Messages(new SaveSurveyOwnersDto { PrimaryRoleId = 1, SecondaryRoleIds = null! })
            .Should().Equal("At least one secondary owner is required.");
    }

    [Fact]
    public void TooManySecondaries_Fails()
    {
        Messages(Request(1, [.. Enumerable.Range(2, 1000)])).Should().Equal("A survey can have at most 999 secondary owners.");
    }

    [Theory]
    [InlineData(new[] { 2, 0 }, "Secondary owners must be valid IDs.")]
    [InlineData(new[] { 2, 2 }, "Secondary owners must be distinct.")]
    [InlineData(new[] { 2, 1 }, "The primary owner cannot also be a secondary owner.")]
    public void BadSecondaries_Fail(int[] secondaries, string message)
    {
        Messages(Request(1, secondaries)).Should().Equal(message);
    }

    private static SaveSurveyOwnersDto Request(int primary, params int[] secondaries)
    {
        return new SaveSurveyOwnersDto { PrimaryRoleId = primary, SecondaryRoleIds = secondaries };
    }

    private IEnumerable<string> Messages(SaveSurveyOwnersDto dto)
    {
        return _validator.Validate(dto).Errors.Select(e => e.ErrorMessage);
    }
}
