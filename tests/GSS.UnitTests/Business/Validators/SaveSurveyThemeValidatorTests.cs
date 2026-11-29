using System.Text.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SaveSurveyThemeValidatorTests
{
    private readonly SaveSurveyThemeDtoValidator _validator = new();

    [Fact]
    public void AcceptsATheme_WithOrWithoutADepartment()
    {
        Errors(Theme()).Should().BeEmpty();
        Errors(Theme() with { DepartmentId = null, LockedPaths = [] }).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void NeedsAName(string? name)
    {
        Errors(Theme() with { Name = name }).Should().Equal("Name is required.");
    }

    [Fact]
    public void RejectsALongName_AndAnInvalidDepartment()
    {
        Errors(Theme() with { Name = new string('a', 101) }).Should().Equal("Name must be at most 100 characters.");
        Errors(Theme() with { DepartmentId = 0 }).Should().Equal("Department must be a valid ID.");
    }

    [Fact]
    public void NeedsTokensAndLocks()
    {
        Errors(Theme() with { Tokens = null }).Should().Equal("Tokens is required.");
        Errors(Theme() with { LockedPaths = null }).Should().Equal("Locked settings is required; send an empty list for none.");
    }

    [Fact]
    public void RejectsAnInvalidToken_NamingIt()
    {
        var errors = Errors(Theme() with { Tokens = Tokens(("color.primary", "\"#FFFF00\""), ("color.text", "\"#000000\"")) });

        errors.Should().BeEquivalentTo(
            "'color.primary' is too light: white text on it must have a contrast of at least 4.5:1.",
            "'color.text' is not a design setting.");
    }

    [Fact]
    public void RejectsUnknownOrRepeatedLocks()
    {
        Errors(Theme() with { LockedPaths = ["color.text"] }).Should().Equal("'color.text' is not a design setting.");
        Errors(Theme() with { LockedPaths = ["density", "density"] }).Should().Equal("Each setting can be locked once.");
    }

    private static SaveSurveyThemeDto Theme()
    {
        return new SaveSurveyThemeDto
        {
            DepartmentId = 30,
            Name = "Sabha",
            Tokens = Tokens(("color.primary", "\"#A33A3A\""), ("header.imageAssetId", "4")),
            LockedPaths = ["color.primary"]
        };
    }

    private static Dictionary<string, JsonElement> Tokens(params (string Path, string Json)[] tokens)
    {
        return tokens.ToDictionary(t => t.Path, t => JsonDocument.Parse(t.Json).RootElement.Clone());
    }

    private string[] Errors(SaveSurveyThemeDto dto)
    {
        return [.. _validator.Validate(dto).Errors.Select(e => e.ErrorMessage)];
    }
}
