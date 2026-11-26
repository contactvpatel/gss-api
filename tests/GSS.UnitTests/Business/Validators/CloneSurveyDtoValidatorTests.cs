using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class CloneSurveyDtoValidatorTests
{
    private readonly CloneSurveyDtoValidator _validator = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyName_Fails(string name)
    {
        var result = _validator.Validate(new CloneSurveyDto { Name = name });

        result.Errors.Select(e => e.ErrorMessage).Should().Equal("Name is required.");
    }

    [Fact]
    public void NameOf250_Passes_251_Fails()
    {
        _validator.Validate(new CloneSurveyDto { Name = new string('a', 250) }).IsValid.Should().BeTrue();

        var result = _validator.Validate(new CloneSurveyDto { Name = new string('a', 251) });

        result.Errors.Select(e => e.ErrorMessage).Should().Equal("Name must be at most 250 characters.");
    }
}
