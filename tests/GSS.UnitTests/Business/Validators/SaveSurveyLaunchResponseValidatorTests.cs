using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SaveSurveyLaunchResponseValidatorTests
{
    private readonly SaveSurveyLaunchResponseDtoValidator _validator = new();

    [Fact]
    public void NullAnswers_FailsWithOneMessage_AndNeverThrows()
    {
        var result = _validator.Validate(new SaveSurveyLaunchResponseDto { Answers = null! });

        result.Errors.Select(e => e.ErrorMessage).Should().Equal("Answers are required.");
    }

    [Fact]
    public void NullAnswer_AndARepeatedQuestion_Fail()
    {
        var answer = new SurveyLaunchAnswerDto { QuestionId = 4, Value = "a" };

        _validator.Validate(new SaveSurveyLaunchResponseDto { Answers = [answer, null!] })
            .Errors.Select(e => e.ErrorMessage).Should().Contain("An answer cannot be null.");
        _validator.Validate(new SaveSurveyLaunchResponseDto { Answers = [answer, answer with { Value = "b" }] })
            .Errors.Select(e => e.ErrorMessage).Should().Equal("Each question can be answered once.");
    }

    [Fact]
    public void Answers_NeedAQuestion_APositiveOption_AndAtMost10000Characters()
    {
        var result = _validator.Validate(new SaveSurveyLaunchResponseDto
        {
            Answers =
            [
                new SurveyLaunchAnswerDto { QuestionId = 0 },
                new SurveyLaunchAnswerDto { QuestionId = 5, ResponseId = 0 },
                new SurveyLaunchAnswerDto { QuestionId = 6, Value = new string('x', 10_001) }
            ]
        });

        result.Errors.Select(e => e.ErrorMessage).Should().Equal(
            "Question is required.", "Option must be a positive ID.", "An answer must be at most 10000 characters.");
    }

    [Fact]
    public void EmptyAnswers_AndValidAnswers_Pass()
    {
        _validator.Validate(new SaveSurveyLaunchResponseDto()).IsValid.Should().BeTrue();
        _validator.Validate(new SaveSurveyLaunchResponseDto
        {
            Answers = [new SurveyLaunchAnswerDto { QuestionId = 3, ResponseId = 9 }, new SurveyLaunchAnswerDto { QuestionId = 4, Value = "x" }]
        }).IsValid.Should().BeTrue();
    }
}
