using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyOwnerServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;
    private const int Event = 1;
    private const int Report = 2;
    private const int Primary = 49;
    private const int Secondary = 50;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyOwnerRepository> _owners = new();
    private readonly Mock<IMisService> _mis = new();
    private readonly Survey _survey = new() { SurveyId = SurveyId, DepartmentId = Department, SurveyAssignmentTypeId = Report };
    private readonly List<SurveyOwner> _stored = [];
    private readonly List<SurveyCode> _codes =
    [
        new() { GroupName = "SurveyAssignmentTypeId", CodeId = Event, Name = "Event" },
        new() { GroupName = "SurveyAssignmentTypeId", CodeId = Report, Name = "Karyakar Report" },
        new() { GroupName = "SurveyOwnerTypeId", CodeId = Primary, Name = "Primary" },
        new() { GroupName = "SurveyOwnerTypeId", CodeId = Secondary, Name = "Secondary" }
    ];
    private readonly List<(int RoleId, int Type)> _added = [];
    private readonly List<int> _removed = [];
    private readonly SurveyOwnerService _service;

    public SurveyOwnerServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _codes);
        _owners.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _stored);
        _owners.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyOwner>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<SurveyOwner> rows, CancellationToken _) =>
            {
                rows.Should().OnlyContain(o => o.SurveyId == SurveyId);
                _added.AddRange(rows.Select(o => (o.RoleId, o.SurveyOwnerTypeId)));
            });
        _owners.Setup(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyOwner>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<SurveyOwner> rows, CancellationToken _) => _removed.AddRange(rows.Select(o => o.Id)));
        _mis.Setup(s => s.GetDepartmentByIdAsync(Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentDto { DepartmentId = Department, DivisionId = 5, DepartmentName = "d", DepartmentCode = "D" });
        _mis.Setup(s => s.GetRolesByDepartmentIdAsync(Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Role(500), Role(501), Role(502)]);
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyOwnerService(
            _surveys.Object, _owners.Object, _mis.Object, unitOfWork.Object, NullLogger<SurveyOwnerService>.Instance);
    }

    [Fact]
    public async Task GetAsync_NoOwners_HasNullPrimary_AndNoMisCall()
    {
        var owners = (await _service.GetAsync(SurveyId)).Value;

        owners.PrimaryRoleId.Should().BeNull();
        owners.SecondaryRoleIds.Should().BeEmpty();
        _mis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAsync_ReturnsPrimaryAndDistinctSecondaries()
    {
        _stored.AddRange(
        [
            Stored(1, 501, Secondary), Stored(2, 500, Primary), Stored(3, 502, Primary), Stored(4, 501, Secondary),
            Stored(5, 502, Secondary)
        ]);

        var owners = (await _service.GetAsync(SurveyId)).Value;

        owners.PrimaryRoleId.Should().Be(500);
        owners.SecondaryRoleIds.Should().Equal(501, 502);
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.SaveAsync(404, Request(500, 501))).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_DeletedBeforeTheLock_IsNotFound()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.SaveAsync(SurveyId, Request(500, 501))).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_CallsMisBeforeLocking()
    {
        List<string> calls = [];
        _mis.Setup(s => s.GetRolesByDepartmentIdAsync(Department, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("mis")).ReturnsAsync([Role(500), Role(501)]);
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);

        await _service.SaveAsync(SurveyId, Request(500, 501));

        calls.Should().Equal("mis", "lock");
    }

    [Fact]
    public async Task SaveAsync_New_AddsBothTypes()
    {
        var result = await _service.SaveAsync(SurveyId, Request(500, 501, 502));

        result.Value.Should().Be(SurveyId);
        _added.Should().Equal((500, Primary), (501, Secondary), (502, Secondary));
        _removed.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_KeepsMatching_DeletesRest_AddsNew()
    {
        _stored.AddRange([Stored(1, 500, Primary), Stored(2, 501, Secondary), Stored(3, 502, Secondary)]);

        (await _service.SaveAsync(SurveyId, Request(502, 501))).IsSuccess.Should().BeTrue();

        _removed.Should().Equal(1, 3);
        _added.Should().Equal((502, Primary));
    }

    [Fact]
    public async Task SaveAsync_RolePromoted_IsANewPair()
    {
        _stored.AddRange([Stored(1, 500, Primary), Stored(2, 501, Secondary)]);

        await _service.SaveAsync(SurveyId, Request(501, 500));

        _removed.Should().Equal(1, 2);
        _added.Should().Equal((501, Primary), (500, Secondary));
    }

    [Fact]
    public async Task SaveAsync_StoredRoleOutsideDepartment_Unchanged_IsKept()
    {
        _stored.AddRange([Stored(1, 900, Primary), Stored(2, 901, Secondary)]);

        var result = await _service.SaveAsync(SurveyId, Request(900, 901, 500));

        result.IsSuccess.Should().BeTrue();
        _removed.Should().BeEmpty();
        _added.Should().Equal((500, Secondary));
    }

    [Theory]
    [InlineData(900, 501)]
    [InlineData(500, 900)]
    public async Task SaveAsync_NewRoleOutsideDepartment_Fails(int primary, int secondary)
    {
        var result = await _service.SaveAsync(SurveyId, Request(primary, secondary));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Role 900 is not a role of the survey's department.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_DuplicateStoredRows_ExtraDeleted()
    {
        _stored.AddRange([Stored(1, 500, Primary), Stored(2, 501, Secondary), Stored(3, 501, Secondary)]);

        await _service.SaveAsync(SurveyId, Request(500, 501));

        _removed.Should().Equal(3);
        _added.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_Unchanged_WritesNothing()
    {
        _stored.AddRange([Stored(1, 500, Primary), Stored(2, 501, Secondary)]);

        (await _service.SaveAsync(SurveyId, Request(500, 501))).IsSuccess.Should().BeTrue();

        VerifyNoWrite();
    }

    [Fact]
    public async Task OwnerTypesMissing_Fails()
    {
        _codes.RemoveAll(c => c.Name == "Secondary");

        var read = await _service.GetAsync(SurveyId);
        var saved = await _service.SaveAsync(SurveyId, Request(500, 501));

        read.ErrorMessage.Should().Be("Survey owner types are not configured.");
        saved.IsFailure.Should().BeTrue();
        saved.ErrorMessage.Should().Be("Survey owner types are not configured.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_UnknownDepartment_Fails()
    {
        _survey.DepartmentId = 99;

        var result = await _service.SaveAsync(SurveyId, Request(500, 501));

        result.ErrorMessage.Should().Be("The survey's department is not known to MIS.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_NotKaryakar_IsConflict()
    {
        _survey.SurveyAssignmentTypeId = Event;

        var result = await _service.SaveAsync(SurveyId, Request(500, 501));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Only a Karyakar Report survey has this step.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_DepartmentChanged_IsConflict()
    {
        _surveys.SetupSequence(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_survey)
            .ReturnsAsync(new Survey { SurveyId = SurveyId, DepartmentId = 31, SurveyAssignmentTypeId = Report });

        var result = await _service.SaveAsync(SurveyId, Request(500, 501));

        result.ErrorMessage.Should().Be("The survey changed meanwhile. Try again.");
        VerifyNoWrite();
    }

    private static RoleDto Role(int id)
    {
        return new RoleDto { Id = id, Name = $"role {id}" };
    }

    private static SurveyOwner Stored(int id, int roleId, int type)
    {
        return new SurveyOwner { SurveyOwnerId = id, SurveyId = SurveyId, RoleId = roleId, SurveyOwnerTypeId = type };
    }

    private static SaveSurveyOwnersDto Request(int primary, params int[] secondaries)
    {
        return new SaveSurveyOwnersDto { PrimaryRoleId = primary, SecondaryRoleIds = secondaries };
    }

    private void VerifyNoWrite()
    {
        _added.Should().BeEmpty();
        _removed.Should().BeEmpty();
    }
}
