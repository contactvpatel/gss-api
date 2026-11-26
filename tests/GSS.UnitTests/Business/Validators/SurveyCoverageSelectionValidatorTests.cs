using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SurveyCoverageSelectionValidatorTests
{
    private readonly SurveyCoverageSelectionDtoValidator _validator = new();

    [Fact]
    public void MissingAndEmptyLists_Pass()
    {
        _validator.Validate(new SurveyCoverageSelectionDto()).IsValid.Should().BeTrue();
        _validator.Validate(new SurveyCoverageSelectionDto { RegionIds = [], CenterTypeIds = [], CenterIds = [], ZoneIds = [] })
            .IsValid.Should().BeTrue();
    }

    [Fact]
    public void AThousandIds_Pass()
    {
        _validator.Validate(new SurveyCoverageSelectionDto { CenterIds = [.. Enumerable.Range(1, 1000)] })
            .IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("regions", "Regions")]
    [InlineData("types", "Center types")]
    [InlineData("centers", "Centers")]
    [InlineData("zones", "Zones")]
    public void BadList_Fails_NamingIt(string list, string name)
    {
        Messages(list, [.. Enumerable.Range(1, 1001)]).Should().Equal($"{name} can hold at most 1000 IDs.");
        Messages(list, [1, 0]).Should().Equal($"{name} must be valid IDs.");
        Messages(list, [2, 2]).Should().Equal($"{name} must be distinct.");
    }

    private IEnumerable<string> Messages(string list, int[] ids)
    {
        var selection = list switch
        {
            "regions" => new SurveyCoverageSelectionDto { RegionIds = ids },
            "types" => new SurveyCoverageSelectionDto { CenterTypeIds = ids },
            "centers" => new SurveyCoverageSelectionDto { CenterIds = ids },
            _ => new SurveyCoverageSelectionDto { ZoneIds = ids }
        };
        return _validator.Validate(selection).Errors.Select(e => e.ErrorMessage);
    }
}
