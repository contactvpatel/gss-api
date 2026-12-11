using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class OpenPublicShareLinkDtoValidatorTests
{
    private readonly OpenPublicShareLinkDtoValidator _validator = new();

    [Fact]
    public void CaptchaToken_Present_Passes() =>
        _validator.Validate(new OpenPublicShareLinkDto { CaptchaToken = "0.Zx-token" }).IsValid.Should().BeTrue();

    [Fact]
    public void CaptchaToken_AtTheLimit_Passes() =>
        _validator.Validate(new OpenPublicShareLinkDto { CaptchaToken = new string('a', OpenPublicShareLinkDtoValidator.MaxCaptchaTokenLength) })
            .IsValid.Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CaptchaToken_Missing_Fails(string? token) =>
        _validator.Validate(new OpenPublicShareLinkDto { CaptchaToken = token! }).Errors
            .Should().ContainSingle(e => e.PropertyName == "CaptchaToken");

    [Fact]
    public void CaptchaToken_TooLong_Fails()
    {
        OpenPublicShareLinkDtoValidator.MaxCaptchaTokenLength.Should().Be(4096);
        _validator.Validate(new OpenPublicShareLinkDto { CaptchaToken = new string('a', 4097) }).Errors
            .Should().ContainSingle(e => e.PropertyName == "CaptchaToken");
    }
}
