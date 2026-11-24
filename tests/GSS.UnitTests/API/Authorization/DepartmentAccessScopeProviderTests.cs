using System.Security.Claims;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using GSS.Util.Security;
using Microsoft.AspNetCore.Http;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Authorization;

/// <summary>Own plus ASM-granted departments for the caller's selected position, role and division.</summary>
[Trait("Category", TestCategories.Unit)]
public class DepartmentAccessScopeProviderTests
{
    private const string Token = "user-token";

    private readonly Mock<ICallerValidator> _callerValidator = new();
    private readonly Mock<IAsmService> _asmService = new();

    public DepartmentAccessScopeProviderTests()
    {
        // Caller: position 10 / role 3 / division 7, own departments 11 and 12.
        _callerValidator.Setup(v => v.ValidateAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CallerValidationResult.Valid(new ValidatedCaller("42", 10, 3, 7, [11, 12])));
    }

    [Fact]
    public async Task GetScope_AddsGrantsOfTheSelectedPositionAndRoleInTheSelectedDivision()
    {
        SetupAccess(
            Entry(10, 3, (7, 40), (7, 41), (8, 50)),
            Entry(10, 4, (7, 60)),
            Entry(99, 3, (7, 70)));

        var scope = await CreateProvider().GetScopeAsync(CreateContext(), CancellationToken.None);

        scope.Should().NotBeNull();
        scope!.OwnDepartmentIds.Should().Equal(11, 12);
        scope.GrantedDepartmentIds.Should().Equal(40, 41);
        scope.ManageableDepartmentIds.Should().Equal(11, 12, 40, 41);
        scope.IsGranted(40).Should().BeTrue();
        scope.IsGranted(11).Should().BeFalse();
    }

    [Fact]
    public async Task GetScope_GrantOfAnOwnDepartment_StaysOwn()
    {
        SetupAccess(Entry(10, 3, (7, 11), (7, 40), (7, 40)));

        var scope = await CreateProvider().GetScopeAsync(CreateContext(), CancellationToken.None);

        scope!.GrantedDepartmentIds.Should().Equal(40);
        scope.ManageableDepartmentIds.Should().Equal(11, 12, 40);
    }

    [Fact]
    public async Task GetScope_NoGrantForThePosition_IsOwnDepartmentsOnly()
    {
        SetupAccess(Entry(99, 3, (7, 70)));

        var scope = await CreateProvider().GetScopeAsync(CreateContext(), CancellationToken.None);

        scope!.GrantedDepartmentIds.Should().BeEmpty();
        scope.ManageableDepartmentIds.Should().Equal(11, 12);
    }

    [Fact]
    public async Task GetScope_InvalidCaller_IsNullAndNeverCallsAsm()
    {
        _callerValidator.Setup(v => v.ValidateAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(CallerValidationResult.Invalid("no"));

        var scope = await CreateProvider().GetScopeAsync(CreateContext(), CancellationToken.None);

        scope.Should().BeNull();
        _asmService.Verify(s => s.GetDepartmentAccessAsync(It.IsAny<string>(), It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetScope_IsResolvedOncePerRequest()
    {
        SetupAccess(Entry(10, 3, (7, 40)));
        var provider = CreateProvider();
        var context = CreateContext();

        await provider.GetScopeAsync(context, CancellationToken.None);
        await provider.GetScopeAsync(context, CancellationToken.None);

        _asmService.Verify(s => s.GetDepartmentAccessAsync(Token, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetScope_AsmOutage_Propagates()
    {
        _asmService.Setup(s => s.GetDepartmentAccessAsync(Token, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("asm down"));

        Func<Task> act = () => CreateProvider().GetScopeAsync(CreateContext(), CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private DepartmentAccessScopeProvider CreateProvider()
    {
        return new DepartmentAccessScopeProvider(_callerValidator.Object, _asmService.Object);
    }

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "test"))
        };
        context.Items[HttpContextItemKeys.UserToken] = Token;
        return context;
    }

    private void SetupAccess(params DepartmentAccessDto[] entries)
    {
        _asmService.Setup(s => s.GetDepartmentAccessAsync(Token, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(entries);
    }

    private static DepartmentAccessDto Entry(int positionId, int roleId, params (int Division, int Department)[] departments)
    {
        return new DepartmentAccessDto
        {
            PositionId = positionId,
            RoleId = roleId,
            DepartmentAccess = [.. departments.Select(d => new GrantedDepartmentDto { DivisionId = d.Division, DepartmentId = d.Department })]
        };
    }
}
