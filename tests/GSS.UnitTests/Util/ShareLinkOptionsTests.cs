using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using FluentAssertions;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Xunit;

namespace GSS.UnitTests.Util;

[Trait("Category", TestCategories.Unit)]
public class ShareLinkOptionsTests
{
    private static ShareLinkOptions Valid() => new()
    {
        TokenKeyVersion = 1,
        TokenKeys = { [1] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }
    };

    private static List<ValidationResult> Validate(ShareLinkOptions options) =>
        options.Validate(new ValidationContext(options)).ToList();

    private static List<ValidationResult> ValidateProperties(ShareLinkOptions options)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }

    [Theory]
    [InlineData("https://gss.example.org")]
    [InlineData("https://gss.example.org/")]
    [InlineData("")]
    public void UiBaseUrl_HttpsOrBlank_Passes(string url)
    {
        var options = Valid();
        options.UiBaseUrl = url;

        ValidateProperties(options).Should().BeEmpty();
    }

    [Theory]
    [InlineData("http://gss.example.org")]
    [InlineData("https://localhost")]
    [InlineData("not a url")]
    public void UiBaseUrl_NotExternalHttps_IsRejected(string url)
    {
        var options = Valid();
        options.UiBaseUrl = url;

        ValidateProperties(options).Should().ContainSingle()
            .Which.MemberNames.Should().Contain(nameof(ShareLinkOptions.UiBaseUrl));
    }

    [Fact]
    public void Validate_Passes_ForAValidKey_AndHasLifetimeDefaults()
    {
        var options = Valid();

        Validate(options).Should().BeEmpty();
        options.SignedInLaunchLifetime.Should().Be(TimeSpan.FromHours(2));
        options.PublicLaunchLifetime.Should().Be(TimeSpan.FromHours(2));
    }

    [Fact]
    public void Validate_Fails_ForMissingCurrentKey()
    {
        var options = Valid();
        options.TokenKeyVersion = 2;

        Validate(options).Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("ShareLinks:TokenKeys:2");
    }

    [Fact]
    public void Validate_Fails_ForKeyVersionZero_EvenWithAKeyForIt()
    {
        var options = Valid();
        options.TokenKeyVersion = 0;
        options.TokenKeys[0] = options.TokenKeys[1];

        Validate(options).Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("TokenKeyVersion must be at least 1");
    }

    [Fact]
    public void Validate_Fails_ForKeyNot32Bytes()
    {
        var options = Valid();
        options.TokenKeys[1] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));

        Validate(options).Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("ShareLinks:TokenKeys:1");
    }

    [Fact]
    public void Validate_Fails_ForNonBase64Key()
    {
        var options = Valid();
        options.TokenKeys[1] = "not base64!";

        Validate(options).Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("ShareLinks:TokenKeys:1");
    }

    [Fact]
    public void Validate_Fails_ForALifetimeOutOfRange()
    {
        var options = Valid();
        options.PublicLaunchLifetime = TimeSpan.FromSeconds(10);

        Validate(options).Should().ContainSingle()
            .Which.ErrorMessage.Should().Contain("PublicLaunchLifetime");
    }
}
