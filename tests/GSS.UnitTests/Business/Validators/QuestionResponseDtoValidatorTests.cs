using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class QuestionResponseDtoValidatorTests
{
    private readonly CreateQuestionResponseDtoValidator _create = new();
    private readonly UpdateQuestionResponseDtoValidator _update = new();

    [Fact]
    public void Valid_Passes()
    {
        _create.Validate(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [11, 10] }).IsValid.Should().BeTrue();
        _update.Validate(new UpdateQuestionResponseDto { ResponseIds = [11, 10] }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Create_WithoutQuestion_Fails()
    {
        var result = _create.Validate(new CreateQuestionResponseDto { QuestionId = 0, ResponseIds = [10] });

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("QuestionId");
    }

    [Fact]
    public void NullResponseIds_Fail()
    {
        // "responseIds": null in the body: a child validator skips a null value, so the list needs its own rule.
        var created = _create.Validate(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = null! });
        var updated = _update.Validate(new UpdateQuestionResponseDto { ResponseIds = null! });

        foreach (var result in new[] { created, updated })
        {
            result.Errors.Should().ContainSingle().Which.Should().Match<FluentValidation.Results.ValidationFailure>(
                f => f.PropertyName == "ResponseIds" && f.ErrorMessage == "At least one Response is required.");
        }
    }

    [Theory]
    [InlineData(new int[0], "At least one Response is required.")]
    [InlineData(new[] { 10, 0 }, "Response IDs must be positive.")]
    [InlineData(new[] { 10, 11, 10 }, "A Response can be assigned only once.")]
    public void BadList_Fails(int[] responseIds, string message)
    {
        var result = _update.Validate(new UpdateQuestionResponseDto { ResponseIds = responseIds });

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(message);
    }

    [Fact]
    public void TooManyResponses_Fail()
    {
        int[] ids = [.. Enumerable.Range(1, ResponseIdsValidator.MaxResponses + 1)];

        var result = _update.Validate(new UpdateQuestionResponseDto { ResponseIds = ids });

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("A Question can have at most 200 Responses.");
    }
}
