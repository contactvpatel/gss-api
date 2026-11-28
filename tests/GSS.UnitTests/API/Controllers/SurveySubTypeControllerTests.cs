using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>Department scoping and result mapping of the survey sub-type endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveySubTypeControllerTests
{
    private static readonly int[] Own = [30, 31];
    private static readonly int[] Granted = [40];
    private static readonly int[] Departments = [30, 31, 40];

    private readonly Mock<ISurveySubTypeService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveySubTypeController _controller;

    public SurveySubTypeControllerTests()
    {
        _controller = new SurveySubTypeController(_service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope(Own, Granted));
        _service.Setup(s => s.IsInDepartmentsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _service.Setup(s => s.IsSurveyTypeInDepartmentsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
    }

    [Fact]
    public async Task GetSurveys_ScopesTheNamesToTheCallersDepartments()
    {
        UsingSurveysDto usage = new() { OtherSurveyCount = 2 };
        _service.Setup(s => s.GetSurveysAsync(7, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(usage);

        var result = await _controller.GetSurveys(7, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<Response<UsingSurveysDto>>().Which.Data.Should().BeSameAs(usage);
    }

    [Fact]
    public async Task GetSurveys_OfOneNotTheCallers_Is404()
    {
        _service.Setup(s => s.IsInDepartmentsAsync(7, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.GetSurveys(7, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetSurveysAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAll_ScopesToTheCallersDepartments()
    {
        IReadOnlyList<SurveySubTypeDto> rows = [new() { SurveySubTypeId = 1, SurveyTypeId = 2, Name = "n" }];
        _service.Setup(s => s.GetByDepartmentsAsync(Departments, 2, It.IsAny<CancellationToken>())).ReturnsAsync(rows);

        var result = await _controller.GetAll(2, CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeOfType<Response<IReadOnlyList<SurveySubTypeDto>>>().Which.Data.Should().BeSameAs(rows);
    }

    [Fact]
    public async Task GetAll_InvalidCaller_Is403()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await _controller.GetAll(null, CancellationToken.None);

        result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.Verify(s => s.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetById_OtherDepartment_Is404_LikeAMissingId()
    {
        _service.Setup(s => s.IsInDepartmentsAsync(5, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.GetById(5, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_SurveyTypeOfAnotherDepartment_Is404_AndWritesNothing()
    {
        _service.Setup(s => s.IsSurveyTypeInDepartmentsAsync(9, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.Create(new CreateSurveySubTypeDto { SurveyTypeId = 9, Name = "n", Description = "d" }, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.CreateAsync(It.IsAny<CreateSurveySubTypeDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_Valid_Is201WithTheIdentityInTheLocation()
    {
        CreateSurveySubTypeDto dto = new() { SurveyTypeId = 2, Name = "n", Description = "d" };
        _service.Setup(s => s.CreateAsync(dto, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveySubTypeDto>.Success(new SurveySubTypeDto { SurveySubTypeId = 8, SurveyTypeId = 2, Name = "n", Description = "d" }));

        var result = await _controller.Create(dto, CancellationToken.None);

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.ActionName.Should().Be(nameof(SurveySubTypeController.GetById));
        created.RouteValues.Should().ContainKey("id").WhoseValue.Should().Be(8);
    }

    [Fact]
    public async Task Create_DuplicateName_Is409()
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<CreateSurveySubTypeDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveySubTypeDto>.Conflict("duplicate"));

        var result = await _controller.Create(new CreateSurveySubTypeDto { SurveyTypeId = 2, Name = "n", Description = "d" }, CancellationToken.None);

        result.Result.Should().BeOfType<ConflictObjectResult>();
    }

    [Fact]
    public async Task Update_MovingToAnotherDepartmentsSurveyType_Is404()
    {
        _service.Setup(s => s.IsSurveyTypeInDepartmentsAsync(9, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.Update(5, new UpdateSurveySubTypeDto { SurveyTypeId = 9 }, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.UpdateAsync(It.IsAny<int>(), It.IsAny<UpdateSurveySubTypeDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Update_Valid_Is204()
    {
        _service.Setup(s => s.UpdateAsync(5, It.IsAny<UpdateSurveySubTypeDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveySubTypeDto>.Success(new SurveySubTypeDto { SurveySubTypeId = 5, Name = "n" }));

        var result = await _controller.Update(5, new UpdateSurveySubTypeDto { Name = "n" }, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Delete_OtherDepartment_Is404()
    {
        _service.Setup(s => s.IsInDepartmentsAsync(5, Departments, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        var result = await _controller.Delete(5, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Delete_UsedByActiveSurvey_Is409()
    {
        _service.Setup(s => s.DeleteAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Conflict("in use"));

        var result = await _controller.Delete(5, CancellationToken.None);

        result.Should().BeOfType<ConflictObjectResult>();
    }
}
