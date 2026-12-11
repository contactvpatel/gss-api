using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SurveyShareLinkValidatorTests
{
    private static readonly DateTime Start = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);

    private static CreateSurveyShareLinkDto Valid() => new() { AccessMode = "Public", Label = "Poster" };

    private readonly CreateSurveyShareLinkDtoValidator _create = new();
    private readonly UpdateSurveyShareLinkDtoValidator _update = new();

    [Fact]
    public void Create_Valid_Passes() =>
        _create.Validate(Valid() with { OpensAt = Start, ClosesAt = Start.AddDays(1), MaxResponses = 1 }).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("")]
    [InlineData("sso")]
    [InlineData("Anyone")]
    public void Create_UnknownMode_Fails(string mode) =>
        _create.Validate(Valid() with { AccessMode = mode }).Errors.Should().Contain(e => e.PropertyName == "AccessMode");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_BlankLabel_Fails(string label) =>
        _create.Validate(Valid() with { Label = label }).Errors.Should().Contain(e => e.PropertyName == "Label");

    [Fact]
    public void Create_LabelOver100_Fails() =>
        _create.Validate(Valid() with { Label = new string('x', 101) }).IsValid.Should().BeFalse();

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Create_MaxResponsesBelowOne_Fails(int max) =>
        _create.Validate(Valid() with { MaxResponses = max }).Errors.Should().Contain(e => e.PropertyName == "MaxResponses");

    [Fact]
    public void Create_ClosesNotAfterOpens_Fails()
    {
        _create.Validate(Valid() with { OpensAt = Start, ClosesAt = Start }).IsValid.Should().BeFalse();
        _create.Validate(Valid() with { OpensAt = Start, ClosesAt = Start.AddMinutes(-1) }).IsValid.Should().BeFalse();
    }

    private static UpdateSurveyShareLinkDto ValidUpdate() => new() { Label = "Poster", IsActive = true };

    [Fact]
    public void Update_LabelAndActiveOnly_Passes() => _update.Validate(ValidUpdate()).IsValid.Should().BeTrue();

    [Fact]
    public void Update_OmittedLabel_Fails() =>
        _update.Validate(new UpdateSurveyShareLinkDto { IsActive = true }).Errors.Should().Contain(e => e.PropertyName == "Label");

    [Fact]
    public void Update_OmittedIsActive_Fails() =>
        _update.Validate(new UpdateSurveyShareLinkDto { Label = "x" }).Errors.Should().Contain(e => e.PropertyName == "IsActive");

    [Fact]
    public void Update_BadValues_Fail()
    {
        _update.Validate(ValidUpdate() with { Label = " " }).IsValid.Should().BeFalse();
        _update.Validate(ValidUpdate() with { Label = new string('x', 101) }).IsValid.Should().BeFalse();
        _update.Validate(ValidUpdate() with { MaxResponses = 0 }).IsValid.Should().BeFalse();
        _update.Validate(ValidUpdate() with { OpensAt = Start, ClosesAt = Start }).IsValid.Should().BeFalse();
    }
}
