using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>A typed answer of a formatted question type is stored only in the form the answer form writes.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyAnswerFormatsTests
{
    // A 1x1 transparent PNG.
    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    [Theory]
    [InlineData(QuestionTypeNames.Number, "42")]
    [InlineData(QuestionTypeNames.Number, "-7")]
    [InlineData(QuestionTypeNames.Decimal, "12.25")]
    [InlineData(QuestionTypeNames.Decimal, "-0.5")]
    [InlineData(QuestionTypeNames.Currency, "1499.99")]
    [InlineData(QuestionTypeNames.Currency, "10")]
    [InlineData(QuestionTypeNames.Email, "first.last@example.org")]
    [InlineData(QuestionTypeNames.Phone, "+1 (555) 010-2345")]
    [InlineData(QuestionTypeNames.Phone, "9876543210")]
    [InlineData(QuestionTypeNames.DateTime, "12/06/2026 09:30 PM")]
    [InlineData(QuestionTypeNames.Signature, Png)]
    [InlineData(QuestionTypeNames.Consent, "Agreed")]
    public void Check_AcceptsTheStoredFormat(string type, string value)
    {
        SurveyAnswerFormats.Check(Question(type), value).Should().BeNull();
    }

    [Theory]
    [InlineData(QuestionTypeNames.Number, "4.2", "Enter a whole number.")]
    [InlineData(QuestionTypeNames.Number, "1e3", "Enter a whole number.")]
    [InlineData(QuestionTypeNames.Number, "١٢", "Enter a whole number.")]
    [InlineData(QuestionTypeNames.Decimal, "12.345", "Enter a number with at most 2 decimal places.")]
    [InlineData(QuestionTypeNames.Decimal, "1,000", "Enter a number.")]
    [InlineData(QuestionTypeNames.Currency, "-5", "Enter an amount of zero or more.")]
    [InlineData(QuestionTypeNames.Email, "no-at-sign", "Enter a valid email address.")]
    [InlineData(QuestionTypeNames.Email, "a@localhost", "Enter a valid email address.")]
    [InlineData(QuestionTypeNames.Phone, "12345", "Enter a valid phone number.")]
    [InlineData(QuestionTypeNames.Phone, "call me", "Enter a valid phone number.")]
    [InlineData(QuestionTypeNames.DateTime, "2026-12-06T21:30", "Enter a valid date and time.")]
    [InlineData(QuestionTypeNames.DateTime, "13/40/2026 09:30 PM", "Enter a valid date and time.")]
    [InlineData(QuestionTypeNames.Signature, "data:image/jpeg;base64,AAAA", "The signature could not be read.")]
    [InlineData(QuestionTypeNames.Signature, "data:image/png;base64,not base64!", "The signature could not be read.")]
    [InlineData(QuestionTypeNames.Signature, "data:image/png;base64,AAAAAAAAAAAA", "The signature could not be read.")]
    [InlineData(QuestionTypeNames.Consent, "No", "Consent can only be given.")]
    public void Check_RefusesAnythingElse(string type, string value, string expected)
    {
        SurveyAnswerFormats.Check(Question(type), value).Should().Be(expected);
    }

    [Theory]
    [InlineData(QuestionTypeNames.Number)]
    [InlineData(QuestionTypeNames.Signature)]
    [InlineData(QuestionTypeNames.Consent)]
    public void Check_LeavesABlankAnswerToTheRequiredRule(string type)
    {
        SurveyAnswerFormats.Check(Question(type), null).Should().BeNull();
        SurveyAnswerFormats.Check(Question(type), "  ").Should().BeNull();
    }

    [Theory]
    [InlineData("Text Box")]
    [InlineData("Date")]
    [InlineData("")]
    public void Check_IgnoresTypesWithoutAFormat(string type)
    {
        SurveyAnswerFormats.Check(Question(type), "anything").Should().BeNull();
    }

    [Fact]
    public void Check_DecimalPlacesComeFromTheSettings()
    {
        var threePlaces = Question(QuestionTypeNames.Decimal, new QuestionSettingsDto { DecimalPlaces = 3 });
        var noPlaces = Question(QuestionTypeNames.Currency, new QuestionSettingsDto { DecimalPlaces = 0 });

        SurveyAnswerFormats.Check(threePlaces, "1.125").Should().BeNull();
        SurveyAnswerFormats.Check(threePlaces, "1.1255").Should().Be("Enter a number with at most 3 decimal places.");
        SurveyAnswerFormats.Check(noPlaces, "250").Should().BeNull();
        SurveyAnswerFormats.Check(noPlaces, "250.5").Should().Be("Enter a whole number.");
    }

    [Theory]
    [InlineData(null, "0", null)]
    [InlineData(null, "5", null)]
    [InlineData(null, "6", "Choose a rating from 1 to 5.")]
    [InlineData(10, "10", null)]
    [InlineData(10, "11", "Choose a rating from 1 to 10.")]
    [InlineData(3, "-1", "Choose a rating from 1 to 3.")]
    [InlineData(3, "2.5", "Choose a rating from 1 to 3.")]
    [InlineData(3, "two", "Choose a rating from 1 to 3.")]
    public void Check_RatingIsAWholeNumberUpToItsCount(int? count, string value, string? expected)
    {
        var question = Question(QuestionTypeNames.RatingStar, new QuestionSettingsDto { RatingCount = count });

        SurveyAnswerFormats.Check(question, value).Should().Be(expected);
    }

    /// <summary>A legacy rating whose options name its stars has one star per option, whatever its settings say.</summary>
    [Fact]
    public void Check_RatingWithOptions_CountsItsOptions()
    {
        var question = Question(QuestionTypeNames.RatingStar, new QuestionSettingsDto { RatingCount = 10 }) with
        {
            Responses = [new SurveyResponseOptionDto { ResponseId = 1, Name = "Poor" }, new SurveyResponseOptionDto { ResponseId = 2, Name = "Good" }]
        };

        SurveyAnswerFormats.Check(question, "2").Should().BeNull();
        SurveyAnswerFormats.Check(question, "3").Should().Be("Choose a rating from 1 to 2.");
    }

    [Fact]
    public void Check_RefusesASignatureOverTheSizeLimit()
    {
        string value = Png + new string('A', SurveyAnswerFormats.SignatureMaxLength);

        SurveyAnswerFormats.Check(Question(QuestionTypeNames.Signature), value).Should().Be("The signature could not be read.");
    }

    private static SurveyQuestionDto Question(string type, QuestionSettingsDto? settings = null)
    {
        return new SurveyQuestionDto { QuestionId = 1, QuestionTypeName = type, Settings = settings };
    }
}
