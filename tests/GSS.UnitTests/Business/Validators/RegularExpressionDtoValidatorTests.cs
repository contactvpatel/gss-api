using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class RegularExpressionDtoValidatorTests
{
    private static readonly CreateRegularExpressionDto Valid = new() { Name = "Digits", Pattern = "^\\d+$", ValidationMessage = "Digits only" };

    [Fact]
    public void Create_Valid_Passes() => new CreateRegularExpressionDtoValidator().Validate(Valid).IsValid.Should().BeTrue();

    [Theory]
    [InlineData("(")]
    [InlineData("[a-")]
    public void Create_InvalidPattern_Fails(string pattern)
    {
        var result = new CreateRegularExpressionDtoValidator().Validate(Valid with { Pattern = pattern });

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be("Pattern is not a valid regular expression.");
    }

    [Fact]
    public void Create_MissingRequiredFields_Fails()
    {
        var result = new CreateRegularExpressionDtoValidator().Validate(new CreateRegularExpressionDto());

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["Name", "Pattern", "ValidationMessage"]);
    }

    [Fact]
    public void Create_TooLongFields_Fail()
    {
        var result = new CreateRegularExpressionDtoValidator().Validate(Valid with
        {
            Name = new string('n', 101),
            Description = new string('d', 501),
            ValidationMessage = new string('m', 501)
        });

        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(["Name", "Description", "ValidationMessage"]);
    }

    [Fact]
    public void Update_NullFields_Pass() => new UpdateRegularExpressionDtoValidator().Validate(new UpdateRegularExpressionDto()).IsValid.Should().BeTrue();

    [Fact]
    public void Update_PresentInvalidPattern_Fails() =>
        new UpdateRegularExpressionDtoValidator().Validate(new UpdateRegularExpressionDto { Pattern = "(" }).IsValid.Should().BeFalse();
}
