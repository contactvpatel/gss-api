using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>The manageable departments endpoint: own first, then granted, each marked.</summary>
[Trait("Category", TestCategories.Unit)]
public class DepartmentAccessControllerTests
{
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly DepartmentAccessController _controller;

    public DepartmentAccessControllerTests()
    {
        _controller = new DepartmentAccessController(_scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [Fact]
    public async Task GetManageableDepartments_ListsOwnThenGranted()
    {
        _scopeProvider.Setup(p => p.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([11, 12], [40]));

        var result = await _controller.GetManageableDepartments(CancellationToken.None);

        var ok = result.Result.Should().BeOfType<OkObjectResult>().Subject;
        var data = ok.Value.Should().BeOfType<Response<IReadOnlyList<ManageableDepartmentDto>>>().Subject.Data!;
        data.Select(d => (d.DepartmentId, d.IsGranted)).Should().Equal((11, false), (12, false), (40, true));
    }

    [Fact]
    public async Task GetManageableDepartments_InvalidCaller_Is403()
    {
        _scopeProvider.Setup(p => p.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        var result = await _controller.GetManageableDepartments(CancellationToken.None);

        result.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
    }
}
