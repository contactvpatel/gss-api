using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>A typed answer is matched on the server against the regular expressions of its survey question.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyAnswerPatternsTests
{
    private const string TextBox = "Text Box";

    [Theory]
    [InlineData("12345", null)]
    [InlineData("  12345  ", null)]
    [InlineData("12a45", "Digits only.")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Check_MatchesTheTrimmedAnswer(string? value, string? expected)
    {
        SurveyAnswerPatterns.Check(Question(TextBox, (@"^\d+$", "Digits only.")), value).Should().Be(expected);
    }

    [Fact]
    public void Check_ReportsTheFirstPatternThatFails()
    {
        var question = Question("Text Area (Multiline Text Box)", (@"^\d+$", "Digits only."), ("^.{3}$", "Three characters."));

        SurveyAnswerPatterns.Check(question, "12").Should().Be("Three characters.");
        SurveyAnswerPatterns.Check(question, "ab").Should().Be("Digits only.");
    }

    [Theory]
    [InlineData("Date")]
    [InlineData("Drop Down")]
    public void Check_IgnoresQuestionsThatAreNotTypedText(string type)
    {
        SurveyAnswerPatterns.Check(Question(type, (@"^\d+$", "Digits only.")), "abc").Should().BeNull();
    }

    /// <summary>A deleted expression has a blank pattern; one saved by the old app may not compile.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("([")]
    public void Check_SkipsAPatternThatCannotRun(string pattern)
    {
        SurveyAnswerPatterns.Check(Question(TextBox, (pattern, "Never.")), "abc").Should().BeNull();
    }

    [Fact]
    public void Check_RefusesAnAnswerThePatternCannotBeMatchedAgainstInTime()
    {
        var question = Question(TextBox, ("^(a+)+$", "Letters a only."));

        SurveyAnswerPatterns.Check(question, new string('a', 5_000) + "!").Should().Be("Letters a only.");
    }

    [Fact]
    public void Check_BlankMessage_HasADefaultOne()
    {
        SurveyAnswerPatterns.Check(Question(TextBox, (@"^\d+$", " ")), "a").Should().Be("This answer is not in the expected form.");
    }

    private static SurveyQuestionDto Question(string type, params (string Pattern, string Message)[] validations)
    {
        return new SurveyQuestionDto
        {
            QuestionId = 1,
            QuestionTypeName = type,
            Validations = [.. validations.Select(v => new SurveyQuestionValidationDto { Pattern = v.Pattern, ValidationMessage = v.Message })]
        };
    }
}
