using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>A question's type options are stored as JSON in <c>Question.Settings</c>.</summary>
[Trait("Category", TestCategories.Unit)]
public class QuestionSettingsTests
{
    [Fact]
    public void Serialize_RoundTripsAndTrims()
    {
        var settings = new QuestionSettingsDto { DecimalPlaces = 3, CurrencyCode = " inr ", TermsText = " Terms ", TermsUrl = "https://example.org/terms" };

        string json = QuestionSettings.Serialize(settings)!;

        json.Should().Be("""{"decimalPlaces":3,"currencyCode":"INR","termsText":"Terms","termsUrl":"https://example.org/terms"}""");
        QuestionSettings.Parse(json).Should().Be(new QuestionSettingsDto
        {
            DecimalPlaces = 3,
            CurrencyCode = "INR",
            TermsText = "Terms",
            TermsUrl = "https://example.org/terms"
        });
    }

    [Fact]
    public void Serialize_StoresTheRatingSymbolLowerCase()
    {
        string json = QuestionSettings.Serialize(new QuestionSettingsDto { RatingCount = 10, RatingIcon = " Heart " })!;

        json.Should().Be("""{"ratingCount":10,"ratingIcon":"heart"}""");
        QuestionSettings.Parse(json).Should().Be(new QuestionSettingsDto { RatingCount = 10, RatingIcon = "heart" });
    }

    /// <summary>Null keeps the stored settings on update; an empty object clears them.</summary>
    [Fact]
    public void Serialize_NullIsNull_EmptyIsEmptyObject()
    {
        QuestionSettings.Serialize(null).Should().BeNull();
        QuestionSettings.Serialize(new QuestionSettingsDto()).Should().Be("{}");
        QuestionSettings.Serialize(new QuestionSettingsDto { CurrencyCode = "  " }).Should().Be("{}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("[1]")]
    public void Parse_NoUsableSettings_IsNull(string? stored)
    {
        QuestionSettings.Parse(stored).Should().BeNull();
    }

    [Theory]
    [InlineData(null, 2)]
    [InlineData(0, 0)]
    [InlineData(6, 6)]
    [InlineData(9, 2)]
    public void DecimalPlaces_DefaultsToTwo(int? stored, int expected)
    {
        QuestionSettings.DecimalPlaces(new QuestionSettingsDto { DecimalPlaces = stored }).Should().Be(expected);
    }

    [Fact]
    public void Validator_AcceptsValidSettings()
    {
        var result = new QuestionSettingsValidator().Validate(new QuestionSettingsDto
        {
            DecimalPlaces = 4,
            CurrencyCode = "eur",
            TermsText = "I agree.",
            TermsUrl = "https://example.org/terms",
            RatingCount = 3,
            RatingIcon = "THUMB"
        });

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(2, null, "Rating must have between 3 and 10 symbols.")]
    [InlineData(11, null, "Rating must have between 3 and 10 symbols.")]
    [InlineData(null, "smiley", "Rating symbol must be one of: star, heart, thumb.")]
    public void Validator_RefusesAnInvalidRating(int? count, string? icon, string expected)
    {
        var result = new QuestionSettingsValidator().Validate(new QuestionSettingsDto { RatingCount = count, RatingIcon = icon });

        result.Errors.Select(e => e.ErrorMessage).Should().ContainSingle().Which.Should().Be(expected);
    }

    [Theory]
    [InlineData(7, null, null, "Decimal places must be between 0 and 6.")]
    [InlineData(-1, null, null, "Decimal places must be between 0 and 6.")]
    [InlineData(null, "US", null, "Currency must be a three-letter ISO 4217 code, e.g. USD.")]
    [InlineData(null, "U$D", null, "Currency must be a three-letter ISO 4217 code, e.g. USD.")]
    [InlineData(null, null, "http://example.org/terms", "Terms link must be an absolute https address.")]
    [InlineData(null, null, "/terms", "Terms link must be an absolute https address.")]
    public void Validator_RefusesInvalidSettings(int? places, string? currency, string? url, string expected)
    {
        var result = new QuestionSettingsValidator().Validate(new QuestionSettingsDto
        {
            DecimalPlaces = places,
            CurrencyCode = currency,
            TermsUrl = url
        });

        result.Errors.Select(e => e.ErrorMessage).Should().ContainSingle().Which.Should().Be(expected);
    }

    [Fact]
    public void Validator_RefusesTermsOverTheLengthLimit()
    {
        var result = new QuestionSettingsValidator().Validate(new QuestionSettingsDto
        {
            TermsText = new string('a', QuestionSettings.TermsTextMaxLength + 1)
        });

        result.IsValid.Should().BeFalse();
    }
}
