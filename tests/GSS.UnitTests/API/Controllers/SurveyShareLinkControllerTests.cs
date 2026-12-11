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
using Microsoft.AspNetCore.Mvc.Routing;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

[Trait("Category", TestCategories.Unit)]
public class SurveyShareLinkControllerTests
{
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyShareLinkService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly SurveyShareLinkController _controller;
    private static readonly SurveyShareLinkDto Link = new() { ShareLinkId = 7, AccessMode = "Sso", Label = "Poster", IsActive = true };

    public SurveyShareLinkControllerTests()
    {
        _controller = new SurveyShareLinkController(_surveys.Object, _service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
        _surveys.Setup(s => s.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
    }

    private static MethodInfo Action(string name) => typeof(SurveyShareLinkController).GetMethod(name)!;

    [Theory]
    [InlineData("List", typeof(HttpGetAttribute), "", AccessType.View)]
    [InlineData("Create", typeof(HttpPostAttribute), "", AccessType.Create)]
    [InlineData("Update", typeof(HttpPutAttribute), "{linkId:int:min(1)}", AccessType.Update)]
    [InlineData("Delete", typeof(HttpDeleteAttribute), "{linkId:int:min(1)}", AccessType.Delete)]
    public void Actions_HaveTheRouteAndSurveysPermission(string name, Type verb, string template, AccessType access)
    {
        var method = Action(name);

        ((HttpMethodAttribute)method.GetCustomAttribute(verb)!).Template.Should().Be(template.Length == 0 ? null : template);
        var asm = method.GetCustomAttribute<AsmAuthorizeAttribute>()!;
        asm.Module.Should().Be(ModuleCode.Surveys);
        ((AsmPermissionRequirement)asm.GetRequirements().Single()).AnyOf.Should().ContainSingle()
            .Which.Access.Should().Be(access);
    }

    [Fact]
    public void Controller_IsUnderTheSurveyShareLinksRoute_AndExtendsTheScopedBase()
    {
        typeof(SurveyShareLinkController).GetCustomAttribute<RouteAttribute>()!.Template
            .Should().Be("api/v{version:apiVersion}/surveys/{id:int:min(1)}/share-links");
        typeof(SurveyShareLinkController).BaseType.Should().Be(typeof(SurveyScopedControllerBase));
    }

    [Fact]
    public void OnlyCreate_IsIdempotent()
    {
        Action("Create").GetCustomAttribute<IdempotentAttribute>().Should().NotBeNull();
        foreach (string name in new[] { "List", "Update", "Delete" })
        {
            Action(name).GetCustomAttribute<IdempotentAttribute>().Should().BeNull();
        }
    }

    [Theory]
    [InlineData("list")]
    [InlineData("create")]
    [InlineData("update")]
    [InlineData("delete")]
    public async Task EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService(string action)
    {
        _surveys.Setup(s => s.IsInDepartmentsAsync(5, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        (await CallAsync(action)).Should().BeOfType<NotFoundObjectResult>();
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task List_Is200()
    {
        _service.Setup(s => s.ListAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyShareLinkDto>>.Success([Link]));

        (await CallAsync("list")).Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task Create_Is201WithTheLink()
    {
        _service.Setup(s => s.CreateAsync(5, It.IsAny<CreateSurveyShareLinkDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyShareLinkDto>.Success(Link));

        var result = await CallAsync("create");

        result.Should().BeOfType<CreatedAtActionResult>().Which.StatusCode.Should().Be(StatusCodes.Status201Created);
    }

    [Theory]
    [InlineData(false, typeof(ConflictObjectResult))]
    [InlineData(true, typeof(BadRequestObjectResult))]
    public async Task Create_RuleFailures_Map409And400(bool failure, Type expected)
    {
        _service.Setup(s => s.CreateAsync(5, It.IsAny<CreateSurveyShareLinkDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(failure ? Result<SurveyShareLinkDto>.Failure("no") : Result<SurveyShareLinkDto>.Conflict("no"));

        (await CallAsync("create")).Should().BeOfType(expected);
    }

    [Fact]
    public async Task Update_Is200WithTheLink_AndMissingIs404()
    {
        _service.Setup(s => s.UpdateAsync(5, 7, It.IsAny<UpdateSurveyShareLinkDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyShareLinkDto>.Success(Link));
        _service.Setup(s => s.UpdateAsync(5, 8, It.IsAny<UpdateSurveyShareLinkDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyShareLinkDto>.NotFound());

        (await _controller.Update(5, 7, new UpdateSurveyShareLinkDto(), CancellationToken.None)).Result.Should().BeOfType<OkObjectResult>();
        (await _controller.Update(5, 8, new UpdateSurveyShareLinkDto(), CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task Delete_Is204_AndMissingIs404()
    {
        _service.Setup(s => s.DeleteAsync(5, 7, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.Success(7));
        _service.Setup(s => s.DeleteAsync(5, 8, It.IsAny<CancellationToken>())).ReturnsAsync(Result<int>.NotFound());

        (await _controller.Delete(5, 7, CancellationToken.None)).Should().BeOfType<NoContentResult>();
        (await _controller.Delete(5, 8, CancellationToken.None)).Should().BeOfType<NotFoundObjectResult>();
    }

    private async Task<object?> CallAsync(string action)
    {
        var ct = CancellationToken.None;
        return action switch
        {
            "list" => (await _controller.List(5, ct)).Result,
            "create" => (await _controller.Create(5, new CreateSurveyShareLinkDto(), ct)).Result,
            "update" => (await _controller.Update(5, 7, new UpdateSurveyShareLinkDto(), ct)).Result,
            _ => await _controller.Delete(5, 7, ct)
        };
    }
}
