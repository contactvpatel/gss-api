using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

/// <summary>
/// The choices of MIS drop downs, built from the respondent's position as the old answer form built them.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyExternalOptionsServiceTests
{
    private const int DivisionId = 3;
    private const int RegionLevel = 2;
    private const int CenterLevel = 3;

    private readonly Mock<GSS.Core.Interfaces.Services.IMisService> _coreMis = new();
    private readonly Mock<GSS.Business.Services.Interfaces.IMisService> _mis = new();
    private readonly SurveyExternalOptionsService _service;

    public SurveyExternalOptionsServiceTests()
    {
        _service = new SurveyExternalOptionsService(
            _coreMis.Object, _mis.Object, TestCache.Create(), Options.Create(new SurveyDropDownOptions()));
        _mis.Setup(m => m.GetGeoLevelsAsync(DivisionId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new MisGeoLevelDto { DivisionId = DivisionId, GeoLevelId = 1, Name = "Division" },
            new MisGeoLevelDto { DivisionId = DivisionId, GeoLevelId = RegionLevel, Name = "Region" },
            new MisGeoLevelDto { DivisionId = DivisionId, GeoLevelId = CenterLevel, Name = "Center" }
        ]);
    }

    [Fact]
    public async Task CenterChoices_TolerateAnEntityMisListsTwice()
    {
        // MIS has been seen listing one entity twice in a division's entities.
        _mis.Setup(m => m.GetEntitiesAsync(DivisionId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            Entity(10009, CenterLevel, "Edison"),
            Entity(10009, CenterLevel, "Edison"),
            Entity(10010, CenterLevel, "Atlanta")
        ]);
        SetPosition(new MisEntityModel { EntityId = 10009, Name = "Edison" }, new MisEntityModel { EntityId = 10010, Name = "Atlanta" });

        var choices = await _service.GetAsync([Question(7, SurveyExternalOptionsService.CenterDropDown)], 51141);

        choices[7].Select(c => (c.Value, c.Label)).Should().Equal((10010, "Atlanta"), (10009, "Edison"));
    }

    private void SetPosition(params MisEntityModel[] assigned)
    {
        _coreMis.Setup(m => m.GetPositionDetailAsync(51141, It.IsAny<CancellationToken>())).ReturnsAsync(new MisPositionDetailModel
        {
            PositionId = 51141,
            Departments = [new DepartmentModel { DepartmentId = 9, DivisionId = DivisionId }],
            AssignedEntities = [.. assigned]
        });
    }

    private static MisEntityDto Entity(int id, int level, string name)
    {
        return new MisEntityDto { DivisionId = DivisionId, EntityId = id, GeoLevelId = level, Name = name };
    }

    private static SurveyQuestionDto Question(int questionId, string type)
    {
        return new SurveyQuestionDto { QuestionId = questionId, QuestionTypeName = type };
    }
}
