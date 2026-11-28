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

/// <summary>The surveys a regular expression change would reach: named only for the caller's departments.</summary>
[Trait("Category", TestCategories.Unit)]
public class RegularExpressionControllerTests
{
    private static readonly int[] Departments = [30, 40];

    private readonly Mock<IRegularExpressionService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly RegularExpressionController _controller;

    public RegularExpressionControllerTests()
    {
        _controller = new RegularExpressionController(_service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
        _service.Setup(s => s.GetByIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<RegularExpressionDto>.Success(new RegularExpressionDto { RegularExpressionId = 7 }));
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
    public async Task GetSurveys_OfAMissingExpression_Is404()
    {
        _service.Setup(s => s.GetByIdAsync(8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<RegularExpressionDto>.NotFound());

        var result = await _controller.GetSurveys(8, CancellationToken.None);

        result.Result.Should().BeOfType<NotFoundObjectResult>();
        _service.Verify(s => s.GetSurveysAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetSurveys_WithoutAScope_Is403()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await _controller.GetSurveys(7, CancellationToken.None);

        result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }
}
