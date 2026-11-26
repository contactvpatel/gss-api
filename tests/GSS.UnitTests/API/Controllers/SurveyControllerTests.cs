using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>Department scoping of the survey endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyControllerTests
{
    private static readonly int[] Own = [30];
    private static readonly int[] Granted = [40];

    private readonly Mock<ISurveyService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyController _controller;

    public SurveyControllerTests()
    {
        _controller = new SurveyController(_service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope(Own, Granted));
    }

    [Fact]
    public async Task GetAll_ScopesToTheCallersDepartments()
    {
        IReadOnlyList<SurveyDto> rows = [new() { SurveyId = 5 }];
        _service.Setup(s => s.GetByDepartmentsAsync(new[] { 30, 40 }, It.IsAny<CancellationToken>())).ReturnsAsync(rows);

        var result = await _controller.GetAll(CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
        _service.Verify(s => s.GetByDepartmentsAsync(new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetById_OtherDepartment_Is404()
    {
        var result = await _controller.GetById(5, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetDetailAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetById_InScope_ReadsTheDetail()
    {
        InScope(5);
        _service.Setup(s => s.GetDetailAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDto>.Success(new SurveyDto { SurveyId = 5 }));

        var result = await _controller.GetById(5, CancellationToken.None);

        result.Result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Create_DepartmentNotTheCallers_Is404WithoutCreating()
    {
        var result = await _controller.Create(new CreateSurveyDto { DepartmentId = 99 }, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.CreateAsync(It.IsAny<CreateSurveyDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_Valid_Is201PointingAtGetById()
    {
        _service.Setup(s => s.CreateAsync(It.IsAny<CreateSurveyDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDto>.Success(new SurveyDto { SurveyId = 7 }));

        var result = await _controller.Create(new CreateSurveyDto { DepartmentId = 40 }, CancellationToken.None);

        var created = result.Result.Should().BeOfType<CreatedAtActionResult>().Subject;
        created.ActionName.Should().Be(nameof(SurveyController.GetById));
        created.RouteValues!["id"].Should().Be(7);
    }

    [Fact]
    public async Task Update_ToADepartmentNotTheCallers_Is404WithoutUpdating()
    {
        InScope(5);

        var result = await _controller.Update(5, new UpdateSurveyDto { DepartmentId = 99 }, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
        VerifyNoUpdate();
    }

    [Fact]
    public async Task Update_OtherDepartmentsSurvey_Is404WithoutUpdating()
    {
        var result = await _controller.Update(5, new UpdateSurveyDto { Name = "n" }, CancellationToken.None);

        result.Should().BeOfType<NotFoundObjectResult>();
        VerifyNoUpdate();
    }

    [Fact]
    public async Task Delete_InScope_Is204()
    {
        InScope(5);
        _service.Setup(s => s.DeleteAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(5));

        var result = await _controller.Delete(5, CancellationToken.None);

        result.Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Actions_WithoutAScope_Are403()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        IActionResult?[] results =
        [
            (await _controller.GetAll(CancellationToken.None)).Result,
            (await _controller.GetById(5, CancellationToken.None)).Result,
            (await _controller.Create(new CreateSurveyDto { DepartmentId = 30 }, CancellationToken.None)).Result,
            await _controller.Update(5, new UpdateSurveyDto(), CancellationToken.None),
            await _controller.Delete(5, CancellationToken.None)
        ];

        results.Should().AllSatisfy(r => r.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden));
        _service.VerifyNoOtherCalls();
    }

    private void InScope(int surveyId)
    {
        _service.Setup(s => s.IsInDepartmentsAsync(surveyId, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private void VerifyNoUpdate()
    {
        _service.Verify(s => s.UpdateAsync(It.IsAny<int>(), It.IsAny<UpdateSurveyDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
