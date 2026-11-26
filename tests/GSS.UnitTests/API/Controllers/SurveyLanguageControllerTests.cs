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

/// <summary>Department scoping and status codes of the survey language endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyLanguageControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyLanguageService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyLanguageController _controller;

    public SurveyLanguageControllerTests()
    {
        _controller = new SurveyLanguageController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Theory]
    [InlineData("get")]
    [InlineData("put")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        var result = await CallAsync(action);

        result.Should().BeOfType<NotFoundObjectResult>();
        _surveys.Verify(s => s.IsInDepartmentsAsync(5, new[] { 30, 40 }, It.IsAny<CancellationToken>()), Times.Once);
        _service.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("get")]
    [InlineData("put")]
    public async Task EveryAction_WithoutAScope_Is403(string action)
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await CallAsync(action);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Get_Valid_Is200()
    {
        InScope();
        _service.Setup(s => s.GetAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLanguagesDto>.Success(new SurveyLanguagesDto()));

        (await CallAsync("get")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Put_Valid_Is204()
    {
        InScope();
        _service.Setup(s => s.UpdateAsync(5, It.IsAny<UpdateSurveyLanguagesDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Success(5));

        (await CallAsync("put")).Should().BeOfType<NoContentResult>();
    }

    [Fact]
    public async Task Put_UnknownLanguage_Is400()
    {
        InScope();
        _service.Setup(s => s.UpdateAsync(5, It.IsAny<UpdateSurveyLanguagesDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<int>.Failure("no"));

        (await CallAsync("put")).Should().BeOfType<BadRequestObjectResult>();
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
            "get" => (await _controller.GetLanguages(5, CancellationToken.None)).Result,
            "put" => await _controller.UpdateLanguages(5, new UpdateSurveyLanguagesDto(), CancellationToken.None),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }
}
