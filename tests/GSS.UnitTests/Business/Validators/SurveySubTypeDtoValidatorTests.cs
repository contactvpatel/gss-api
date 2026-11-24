using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SurveySubTypeDtoValidatorTests
{
    private readonly CreateSurveySubTypeDtoValidator _create = new();
    private readonly UpdateSurveySubTypeDtoValidator _update = new();

    [Fact]
    public void Create_Valid_Passes()
    {
        _create.Validate(new CreateSurveySubTypeDto { SurveyTypeId = 1, Name = "Pulse", Description = "Short" }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(0, "Pulse", "d", "SurveyTypeId")]
    [InlineData(1, "", "d", "Name")]
    [InlineData(1, "   ", "d", "Name")]
    [InlineData(1, "Pulse", "", "Description")]
    public void Create_MissingRequiredField_Fails(int surveyTypeId, string name, string description, string property)
    {
        var result = _create.Validate(new CreateSurveySubTypeDto { SurveyTypeId = surveyTypeId, Name = name, Description = description });

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(property);
    }

    [Fact]
    public void Create_TooLong_Fails()
    {
        var result = _create.Validate(new CreateSurveySubTypeDto
        {
            SurveyTypeId = 1,
            Name = new string('n', CreateSurveySubTypeDtoValidator.NameMaxLength + 1),
            Description = new string('d', CreateSurveySubTypeDtoValidator.DescriptionMaxLength + 1)
        });

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["Name", "Description"]);
    }

    [Fact]
    public void Update_AllNull_Passes()
    {
        _update.Validate(new UpdateSurveySubTypeDto()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Update_BlankOrInvalidPresentField_Fails()
    {
        var result = _update.Validate(new UpdateSurveySubTypeDto { SurveyTypeId = 0, Name = " ", Description = "" });

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["SurveyTypeId", "Name", "Description"]);
    }
}
