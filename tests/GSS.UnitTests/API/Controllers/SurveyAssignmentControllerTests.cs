using System.Reflection;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Api.Filters;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>Department scoping, permissions and status codes of the survey assignment endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyAssignmentControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyAssignmentService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyAssignmentController _controller;

    public SurveyAssignmentControllerTests()
    {
        _controller = new SurveyAssignmentController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Theory]
    [InlineData("periods")]
    [InlineData("preview")]
    [InlineData("assign")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _surveys.Verify(s => s.IsInDepartmentsAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("periods")]
    [InlineData("preview")]
    [InlineData("assign")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EveryAction_Valid_Is200()
    {
        InScope();
        _service.Setup(s => s.GetPeriodsAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyAssignmentPeriodDto>>.Success([]));
        _service.Setup(s => s.PreviewAsync(5, It.IsAny<SurveyAssignmentRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyAssignmentSummaryDto>.Success(new SurveyAssignmentSummaryDto()));
        _service.Setup(s => s.AssignAsync(5, It.IsAny<SurveyAssignmentRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyAssignmentSummaryDto>.Success(new SurveyAssignmentSummaryDto()));

        (await CallAsync("periods")).Should().BeOfType<OkObjectResult>();
        (await CallAsync("preview")).Should().BeOfType<OkObjectResult>();
        (await CallAsync("assign")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Failures_Are400_And_Conflicts409()
    {
        InScope();
        _service.Setup(s => s.GetPeriodsAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyAssignmentPeriodDto>>.Conflict("no"));
        _service.Setup(s => s.PreviewAsync(5, It.IsAny<SurveyAssignmentRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyAssignmentSummaryDto>.Failure("no"));
        _service.Setup(s => s.AssignAsync(5, It.IsAny<SurveyAssignmentRequestDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyAssignmentSummaryDto>.Conflict("no"));

        (await CallAsync("periods")).Should().BeOfType<ConflictObjectResult>();
        (await CallAsync("preview")).Should().BeOfType<BadRequestObjectResult>();
        (await CallAsync("assign")).Should().BeOfType<ConflictObjectResult>();
    }

    [Theory]
    [InlineData(nameof(SurveyAssignmentController.GetPeriods))]
    [InlineData(nameof(SurveyAssignmentController.Preview))]
    [InlineData(nameof(SurveyAssignmentController.Assign))]
    public void EveryAction_RequiresAssignmentAccess_AndIsNotIdempotent(string name)
    {
        var action = typeof(SurveyAssignmentController).GetMethod(name)!;

        var permission = action.GetCustomAttribute<AsmAuthorizeAttribute>()!;
        permission.Module.ToAsmCode().Should().Be("SURASG");
        permission.GetRequirements().OfType<AsmPermissionRequirement>().Single().AnyOf
            .Should().Equal(new AsmPermission(ModuleCode.SurveyAssignment, AccessType.Access));
        action.GetCustomAttribute<IdempotentAttribute>().Should().BeNull("the actions call MIS");
    }

    private void InScope()
    {
        _surveys.Setup(s => s.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private async Task<IActionResult?> CallAsync(string action)
    {
        return action switch
        {
            "periods" => (await _controller.GetPeriods(5, CancellationToken.None)).Result,
            "preview" => (await _controller.Preview(5, new SurveyAssignmentRequestDto(), CancellationToken.None)).Result,
            "assign" => (await _controller.Assign(5, new SurveyAssignmentRequestDto(), CancellationToken.None)).Result,
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
