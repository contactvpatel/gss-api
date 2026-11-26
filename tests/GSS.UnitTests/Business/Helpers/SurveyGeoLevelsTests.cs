using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyGeoLevelsTests
{
    private static readonly MisGeoLevelDto[] Levels =
    [
        Level(1, "Division"), Level(2, "REGION"), Level(3, "Center"), Level(9, "Center/Hari Mandir"),
        Level(8, "Zone"), Level(12, "parasabha"), Level(13, "Mandal")
    ];

    [Fact]
    public void Selectable_KeepsTheFiveNames_IgnoringCase()
    {
        SurveyGeoLevels.Selectable(Levels).Select(l => l.GeoLevelId).Should().Equal(2, 3, 9, 8, 12);
    }

    [Fact]
    public void ForSchedule_FillsItsOwnSlot_AndLowestOthers()
    {
        SurveyGeoLevels.ForSchedule(Levels, 9).Should().Be(new SurveyCoverageLevels(CoverageLevel.Center, 9, 2, 9, 8));
        SurveyGeoLevels.ForSchedule(Levels, 12).Should().Be(new SurveyCoverageLevels(CoverageLevel.Zone, 12, 2, 3, 12));
        SurveyGeoLevels.ForSchedule(Levels, 2).Should().Be(new SurveyCoverageLevels(CoverageLevel.Region, 2, 2, 3, 8));
    }

    [Fact]
    public void ForSchedule_ALevelTheDivisionLacks_IsAnEmptySlot()
    {
        SurveyGeoLevels.ForSchedule([Level(8, "Zone")], 8).Should().Be(new SurveyCoverageLevels(CoverageLevel.Zone, 8, null, null, 8));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(99)]
    public void ForSchedule_UnsupportedOrUnknown_IsNull(int geoLevelId)
    {
        SurveyGeoLevels.ForSchedule(Levels, geoLevelId).Should().BeNull();
    }

    [Fact]
    public void KindOf_UsesTheName_AndUnknownIsNull()
    {
        SurveyGeoLevels.KindOf(Levels, 3).Should().Be(CoverageLevel.Center);
        SurveyGeoLevels.KindOf(Levels, 9).Should().Be(CoverageLevel.Center);
        SurveyGeoLevels.KindOf(Levels, 12).Should().Be(CoverageLevel.Zone);
        SurveyGeoLevels.KindOf(Levels, 1).Should().BeNull();
        SurveyGeoLevels.KindOf(Levels, 99).Should().BeNull();
    }

    private static MisGeoLevelDto Level(int id, string name)
    {
        return new MisGeoLevelDto { DivisionId = 5, GeoLevelId = id, Name = name };
    }
}
