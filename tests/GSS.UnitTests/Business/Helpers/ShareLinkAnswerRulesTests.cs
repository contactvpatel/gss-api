using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>The extra checks a response saved through a share link must pass.</summary>
[Trait("Category", TestCategories.Unit)]
public class ShareLinkAnswerRulesTests
{
    private static SurveyQuestionDto Question(int id, string type = "Text Box", bool mandatory = false, params int[] options) => new()
    {
        QuestionId = id,
        Name = $"Q{id}",
        QuestionTypeName = type,
        IsMandatory = mandatory,
        Responses = [.. options.Select(o => new SurveyResponseOptionDto { ResponseId = o })]
    };

    private static SurveyLaunchAnswerDto Answer(int id, string? value = "x", int? responseId = null) =>
        new() { QuestionId = id, Value = value, ResponseId = responseId };

    private static SurveyRenderDto Survey(IEnumerable<SurveyQuestionDto> questions, params SurveyFieldRuleDto[] rules) =>
        new() { Questions = [.. questions], FieldRules = rules };

    [Fact]
    public void NoAnswers_OrOnlyBlankOnes_AreRefused()
    {
        var survey = Survey([Question(1)]);

        ShareLinkAnswerRules.Check(survey, []).Should().Be(ShareLinkAnswerRules.NoAnswerMessage);
        ShareLinkAnswerRules.Check(survey, [Answer(1, " ")]).Should().Be(ShareLinkAnswerRules.NoAnswerMessage);
        ShareLinkAnswerRules.Check(survey, [Answer(1)]).Should().BeNull();
    }

    [Fact]
    public void ChoiceAnswer_WithAnOptionButNoValue_CountsAsAnswered()
    {
        var survey = Survey([Question(1, "Drop Down", options: [5])]);

        ShareLinkAnswerRules.Check(survey, [Answer(1, null, 5)]).Should().BeNull();
    }

    [Fact]
    public void RequiredQuestions_MustBeAnswered_AndAreNamed()
    {
        var survey = Survey([Question(1), Question(2, mandatory: true), Question(3, mandatory: true)]);

        ShareLinkAnswerRules.Check(survey, [Answer(1), Answer(2)]).Should().Be("These required questions are not answered: Q3.");
        ShareLinkAnswerRules.Check(survey, [Answer(2), Answer(3)]).Should().BeNull();
    }

    [Fact]
    public void QuestionsTargetedByAnActiveRule_AreNotHeldToTheirMandatoryFlag()
    {
        var rule = new SurveyFieldRuleDto
        {
            IsActive = true,
            Actions = [new SurveyFieldRuleActionDto { QuestionId = 2 }],
            Effects = [new SurveyFieldRuleEffectDto { QuestionId = 3 }]
        };
        var survey = Survey([Question(1), Question(2, mandatory: true), Question(3, mandatory: true), Question(4, mandatory: true)], rule);

        ShareLinkAnswerRules.Check(survey, [Answer(1)]).Should().Be("These required questions are not answered: Q4.");
    }

    [Fact]
    public void AnInactiveRule_ExemptsNothing()
    {
        var rule = new SurveyFieldRuleDto { IsActive = false, Actions = [new SurveyFieldRuleActionDto { QuestionId = 2 }] };
        var survey = Survey([Question(1), Question(2, mandatory: true)], rule);

        ShareLinkAnswerRules.Check(survey, [Answer(1)]).Should().Contain("Q2");
    }

    [Fact]
    public void ASurveyWithABranch_SkipsTheRequiredCheck_ButStillNeedsAnAnswer()
    {
        var rule = new SurveyFieldRuleDto { IsActive = true, Branches = [new SurveyFieldRuleBranchDto { Type = "End" }] };
        var survey = Survey([Question(1), Question(2, mandatory: true)], rule);

        ShareLinkAnswerRules.Check(survey, [Answer(1)]).Should().BeNull();
        ShareLinkAnswerRules.Check(survey, []).Should().Be(ShareLinkAnswerRules.NoAnswerMessage);
    }

    [Theory]
    [InlineData("Text Box")]
    [InlineData("Text Area (Multiline Text Box)")]
    [InlineData("Date")]
    [InlineData("Time")]
    [InlineData("Multiple CheckBox")]
    [InlineData(SurveyExternalOptionsService.PujyaSaintDropDown)]
    public void ValueOnlyAndExternalQuestions_TakeNoOptionId(string type)
    {
        var survey = Survey([Question(1, type)]);

        ShareLinkAnswerRules.Check(survey, [Answer(1, "x", 12345)]).Should().Be("Question 1 takes no option.");
        ShareLinkAnswerRules.Check(survey, [Answer(1)]).Should().BeNull();
    }

    [Fact]
    public void UnratedStarsAndUntickedBoxes_AreBlank_ButTickedAndRatedOnesCount()
    {
        var survey = Survey([Question(1, "Rating Star"), Question(2, "Single Checkbox")]);

        // What the page sends for an untouched rating and an unticked box.
        ShareLinkAnswerRules.Check(survey, [Answer(1, "0"), Answer(2, "false")]).Should().Be(ShareLinkAnswerRules.NoAnswerMessage);
        ShareLinkAnswerRules.Check(survey, [Answer(1, "1"), Answer(2, "false")]).Should().BeNull();
        ShareLinkAnswerRules.Check(survey, [Answer(1, "0"), Answer(2, "true")]).Should().BeNull();
        ShareLinkAnswerRules.Check(survey, [Answer(1, "5")]).Should().BeNull();
    }

    [Fact]
    public void MandatoryRatingAndCheckbox_NeedARatingAndATick()
    {
        var survey = Survey([Question(1, "Text Box"), Question(2, "Rating Star", mandatory: true), Question(3, "Single Checkbox", mandatory: true)]);

        ShareLinkAnswerRules.Check(survey, [Answer(1), Answer(2, "0"), Answer(3, "false")])
            .Should().Be("These required questions are not answered: Q2, Q3.");
        ShareLinkAnswerRules.Check(survey, [Answer(1), Answer(2, "3"), Answer(3, "true")]).Should().BeNull();
    }

    [Fact]
    public void SingleCheckbox_NamesOneOfItsOptions_AndRatingItsSymbolNumber()
    {
        var survey = Survey([Question(1, "Single Checkbox", options: [7]), Question(2, "Rating Star")]);

        ShareLinkAnswerRules.Check(survey, [Answer(1, null, 7)]).Should().BeNull();
        ShareLinkAnswerRules.Check(survey, [Answer(1, null, 8)]).Should().Be("Question 1 takes no option.");
        ShareLinkAnswerRules.Check(survey, [Answer(2, null, 5)]).Should().BeNull();
        ShareLinkAnswerRules.Check(survey, [Answer(2, null, 6)]).Should().Be("Question 2 takes no option.");
        ShareLinkAnswerRules.Check(survey, [Answer(2, null, 0)]).Should().Be("Question 2 takes no option.");
    }
}
