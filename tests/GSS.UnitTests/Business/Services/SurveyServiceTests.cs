using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Business.Validators;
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
public class SurveyServiceTests
{
    private const int Department = 30;
    private const int OtherDepartment = 40;
    private const int SubType = 3;
    private const int OtherSubType = 4;
    private const int AssignmentCode = 1;
    private const int AnonymousCode = 62;
    private const int OtherAssignmentCode = 2;
    private const int OtherAnonymousCode = 63;

    private readonly Mock<ISurveyRepository> _repository = new();
    private readonly SurveyService _service;
    private readonly List<string> _calls = [];
    private readonly List<SurveyActivity> _activity = [];

    public SurveyServiceTests()
    {
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);
        _service = new SurveyService(_repository.Object, unitOfWork.Object, NullLogger<SurveyService>.Instance);
        _repository.Setup(r => r.LockAsync(5, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("lock")).ReturnsAsync(true);
        _repository.Setup(r => r.FindIdsWithCoverageAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.GetActivityAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("activity"))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _activity.Where(a => ids.Contains(a.SurveyId)).ToList());
        SurveySubTypeOwner[] owners =
        [
            new() { SurveySubTypeId = SubType, DepartmentId = Department },
            new() { SurveySubTypeId = OtherSubType, DepartmentId = OtherDepartment }
        ];
        _repository.Setup(r => r.FindActiveSubTypeOwnersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => owners.Where(o => ids.Contains(o.SurveySubTypeId)).ToList());
        _repository.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            Code("SurveyAssignmentTypeId", AssignmentCode, "Event"),
            Code("SurveyAnonymousTypeId", AnonymousCode, "No"),
            Code("SurveyAssignmentTypeId", OtherAssignmentCode, "Karyakar Report"),
            Code("SurveyAnonymousTypeId", OtherAnonymousCode, "Yes")
        ]);
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.AddAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()))
            .Callback<Survey, CancellationToken>((e, _) => e.SurveyId = 7)
            .ReturnsAsync((Survey e, CancellationToken _) => e);
    }

    [Fact]
    public async Task CreateAsync_Valid_IsInactive_WithMultiLanguageOff()
    {
        var result = await _service.CreateAsync(ValidCreate());

        result.IsSuccess.Should().BeTrue();
        result.Value.SurveyId.Should().Be(7);
        result.Value.IsActive.Should().BeFalse();
        _repository.Verify(r => r.AddAsync(
            It.Is<Survey>(e => !e.IsActive && !e.EnableMultiLanguage && e.PrimaryLanguageId == null && e.Name == "Pulse"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(OtherSubType)]
    [InlineData(999)]
    public async Task CreateAsync_SubTypeNotOfTheDepartment_FailsWithoutWriting(int subTypeId)
    {
        var result = await _service.CreateAsync(ValidCreate() with { SurveySubTypeId = subTypeId });

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
        VerifyNothingAdded();
    }

    [Theory]
    [InlineData(999, AnonymousCode)]
    [InlineData(AssignmentCode, 999)]
    [InlineData(AnonymousCode, AnonymousCode)]
    [InlineData(AssignmentCode, AssignmentCode)]
    public async Task CreateAsync_CodeNotOfItsGroup_Fails(int assignmentCode, int anonymousCode)
    {
        var result = await _service.CreateAsync(
            ValidCreate() with { SurveyAssignmentTypeId = assignmentCode, SurveyAnonymousTypeId = anonymousCode });

        result.IsFailure.Should().BeTrue();
        VerifyNothingAdded();
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_IsAllowed()
    {
        (await _service.CreateAsync(ValidCreate())).IsSuccess.Should().BeTrue();
        (await _service.CreateAsync(ValidCreate())).IsSuccess.Should().BeTrue("legacy data has surveys sharing a name");
    }

    [Fact]
    public async Task UpdateAsync_UnchangedInactiveValues_Succeeds()
    {
        // A legacy survey: its sub-type and codes are no longer active.
        SetupCurrent(subTypeId: 99, assignmentCode: 3, anonymousCode: 98);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto
        {
            Name = "Renamed",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = 99,
            SurveyAssignmentTypeId = 3,
            SurveyAnonymousTypeId = 98
        });

        result.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.UpdateAsync(It.Is<Survey>(e => e.Name == "Renamed"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(OtherSubType, null, null)]
    [InlineData(null, 999, null)]
    [InlineData(null, null, 999)]
    public async Task UpdateAsync_NewInvalidReference_Fails(int? subTypeId, int? assignmentCode, int? anonymousCode)
    {
        SetupCurrent();

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto
        {
            SurveySubTypeId = subTypeId,
            SurveyAssignmentTypeId = assignmentCode,
            SurveyAnonymousTypeId = anonymousCode
        });

        result.IsFailure.Should().BeTrue();
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateAsync_DepartmentChangeWithQuestions_IsAConflict()
    {
        SetupCurrent();
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { DepartmentId = OtherDepartment, SurveySubTypeId = OtherSubType });

        result.IsConflict.Should().BeTrue();
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateAsync_DepartmentChangeWithoutQuestions_Succeeds()
    {
        SetupCurrent();

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { DepartmentId = OtherDepartment, SurveySubTypeId = OtherSubType });

        result.IsSuccess.Should().BeTrue();
        result.Value.DepartmentId.Should().Be(OtherDepartment);
    }

    [Fact]
    public async Task UpdateAsync_DepartmentChangeWithCoverage_IsAConflict()
    {
        SetupCurrent();
        _repository.Setup(r => r.FindIdsWithCoverageAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { DepartmentId = OtherDepartment, SurveySubTypeId = OtherSubType });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().StartWith("Remove the survey's coverage before changing the Department.");
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateBasicInfoAsync_LocksTheSurveyBeforeChecking()
    {
        SetupCurrent();
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("check")).ReturnsAsync([]);

        var result = await _service.UpdateBasicInfoAsync(
            5, new UpdateSurveyDto { DepartmentId = OtherDepartment, SurveySubTypeId = OtherSubType });

        result.IsSuccess.Should().BeTrue();
        _calls.Should().Equal("lock", "check");
    }

    [Fact]
    public async Task UpdateBasicInfoAsync_SurveyGone_IsNotFound_WithoutWriting()
    {
        var result = await _service.UpdateBasicInfoAsync(404, new UpdateSurveyDto { Name = "n" });

        result.IsNotFound.Should().BeTrue();
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateAsync_DepartmentChange_RechecksTheCurrentSubType()
    {
        SetupCurrent();

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { DepartmentId = OtherDepartment });

        result.IsFailure.Should().BeTrue("the current sub-type belongs to the old department");
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateAsync_KeepsLanguageColumns_AndActiveState()
    {
        var current = SetupCurrent();
        current.IsActive = true;
        current.EnableMultiLanguage = true;
        current.PrimaryLanguageId = 65;
        current.LanguageMetadata = "{}";

        await _service.UpdateAsync(5, new UpdateSurveyDto { Name = "Renamed" });

        _repository.Verify(r => r.UpdateAsync(
            It.Is<Survey>(e => e.IsActive && e.EnableMultiLanguage && e.PrimaryLanguageId == 65 && e.LanguageMetadata == "{}"
                && e.Description == "d"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task UpdateAsync_NewAssignmentTypeForAnAssignedOrAnsweredSurvey_IsAConflict(bool assigned, bool answered)
    {
        SetupCurrent();
        SetActivity(assigned, answered);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { SurveyAssignmentTypeId = OtherAssignmentCode });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The assignment type of an assigned or answered Survey can't be changed.");
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateAsync_NewAnonymityForAnAnsweredSurvey_IsAConflict()
    {
        SetupCurrent();
        SetActivity(assigned: false, answered: true);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { SurveyAnonymousTypeId = OtherAnonymousCode });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The anonymity of a Survey with collected answers can't be changed.");
        VerifyNothingUpdated();
    }

    [Fact]
    public async Task UpdateAsync_NewAnonymityForAnAssignedSurveyWithoutAnswers_Succeeds()
    {
        SetupCurrent();
        SetActivity(assigned: true, answered: false);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto { SurveyAnonymousTypeId = OtherAnonymousCode });

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_NewAssignmentTypeAndAnonymityBeforeAnyActivity_Succeeds()
    {
        SetupCurrent();

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto
        {
            SurveyAssignmentTypeId = OtherAssignmentCode,
            SurveyAnonymousTypeId = OtherAnonymousCode
        });

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_KeepingBothTypes_LeavesTheRestOpen_WithoutReadingActivity()
    {
        SetupCurrent();
        SetActivity(assigned: true, answered: true);

        var result = await _service.UpdateAsync(5, new UpdateSurveyDto
        {
            Name = "Renamed",
            SurveyAssignmentTypeId = AssignmentCode,
            SurveyAnonymousTypeId = AnonymousCode
        });

        result.IsSuccess.Should().BeTrue();
        _calls.Should().NotContain("activity");
    }

    [Theory]
    [InlineData(false, true, false, "Surveys with collected answers can't be deleted.")]
    [InlineData(true, true, true, "Surveys with collected answers can't be deleted.")]
    [InlineData(true, false, false, "Assigned Surveys can't be deleted.")]
    [InlineData(false, false, true, "Unpublish the Survey before deleting it.")]
    public async Task DeleteAsync_SurveyInUse_IsAConflict(bool assigned, bool answered, bool published, string message)
    {
        SetupCurrent().IsActive = published;
        SetActivity(assigned, answered);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be(message);
        VerifyNothingDeleted();
    }

    [Fact]
    public async Task DeleteAsync_UnusedDraft_Deletes()
    {
        SetupCurrent();

        var result = await _service.DeleteAsync(5);

        result.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.DeleteAsync(It.Is<Survey>(e => e.Id == 5), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteUnderLockAsync_LocksTheSurveyBeforeChecking()
    {
        SetupCurrent();

        var result = await _service.DeleteUnderLockAsync(5);

        result.IsSuccess.Should().BeTrue();
        _calls.Should().Equal("lock", "activity");
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteUnderLockAsync_AlreadyDeleted_Succeeds_AndNeverExisted_IsNotFound()
    {
        _repository.Setup(r => r.ExistsAsync(404, true, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _repository.Setup(r => r.ExistsAsync(405, true, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await _service.DeleteUnderLockAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.DeleteUnderLockAsync(405)).IsSuccess.Should().BeTrue();
        VerifyNothingDeleted();
    }

    [Fact]
    public async Task GetActivityAsync_ReportsWhatTheSurveyHas()
    {
        SetupCurrent();

        (await _service.GetActivityAsync(5)).Value.Should().Be(new SurveyActivityDto());

        SetActivity(assigned: true, answered: true);

        (await _service.GetActivityAsync(5)).Value.Should().Be(new SurveyActivityDto { IsAssigned = true, HasAnswers = true });
    }

    [Fact]
    public async Task GetActivityAsync_Missing_IsNotFound()
    {
        (await _service.GetActivityAsync(5)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetDetailAsync_Missing_IsNotFound()
    {
        (await _service.GetDetailAsync(5)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetDetailAsync_ReturnsTheJoinedValues()
    {
        _repository.Setup(r => r.GetDetailAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = 5, SurveyTypeId = 2, SurveySubTypeName = "person", AssignmentTypeName = "Event" });

        var result = await _service.GetDetailAsync(5);

        result.Value.SurveyTypeId.Should().Be(2);
        result.Value.SurveySubTypeName.Should().Be("person");
        result.Value.AssignmentTypeName.Should().Be("Event");
    }

    [Fact]
    public async Task GetLookupsAsync_PutsEachGroupInItsList()
    {
        _repository.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            Code("SurveyAssignmentTypeId", 1, "assignment"),
            Code("SurveyAnonymousTypeId", 2, "anonymous"),
            Code("PrimaryLanguageId", 3, "language"),
            Code("SurveyFrequencyTypeId", 4, "frequency"),
            Code("SurveyOwnerTypeId", 5, "owner"),
            Code("ActionId", 6, "action"),
            Code("LogicalOperatorId", 7, "logical"),
            Code("ComparisonOperatorId", 8, "comparison")
        ]);

        var lookups = await _service.GetLookupsAsync();

        new[]
        {
            lookups.AssignmentTypes, lookups.AnonymousTypes, lookups.Languages, lookups.FrequencyTypes,
            lookups.OwnerTypes, lookups.Actions, lookups.LogicalOperators, lookups.ComparisonOperators
        }.Select(list => list.Single().Name).Should().Equal(
            "assignment", "anonymous", "language", "frequency", "owner", "action", "logical", "comparison");
    }

    [Fact]
    public void CreateValidator_AcceptsTheLongestText_AndRejectsBlankLongerOrMissingValues()
    {
        CreateSurveyDtoValidator validator = new();

        validator.Validate(ValidCreate() with { Name = new string('n', 250), Description = new string('d', 512) }).IsValid.Should().BeTrue();
        validator.Validate(ValidCreate() with { Name = " " }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { Name = new string('n', 251) }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { Description = "" }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { Description = new string('d', 513) }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { DepartmentId = 0 }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { SurveySubTypeId = 0 }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { SurveyAssignmentTypeId = 0 }).IsValid.Should().BeFalse();
        validator.Validate(ValidCreate() with { SurveyAnonymousTypeId = 0 }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void UpdateValidator_ChecksOnlyTheFieldsPresent()
    {
        UpdateSurveyDtoValidator validator = new();

        validator.Validate(new UpdateSurveyDto()).IsValid.Should().BeTrue();
        validator.Validate(new UpdateSurveyDto { Name = " " }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSurveyDto { Name = new string('n', 251) }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSurveyDto { Description = new string('d', 513) }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSurveyDto { DepartmentId = 0 }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSurveyDto { SurveySubTypeId = 0 }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSurveyDto { SurveyAssignmentTypeId = 0 }).IsValid.Should().BeFalse();
        validator.Validate(new UpdateSurveyDto { SurveyAnonymousTypeId = 0 }).IsValid.Should().BeFalse();
    }

    private static SurveyCode Code(string group, int id, string name)
    {
        return new SurveyCode { GroupName = group, CodeId = id, Name = name, DisplayOrder = 1 };
    }

    private static CreateSurveyDto ValidCreate()
    {
        return new CreateSurveyDto
        {
            Name = "Pulse",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = SubType,
            SurveyAssignmentTypeId = AssignmentCode,
            SurveyAnonymousTypeId = AnonymousCode
        };
    }

    private Survey SetupCurrent(int subTypeId = SubType, int assignmentCode = AssignmentCode, int anonymousCode = AnonymousCode)
    {
        Survey current = new()
        {
            SurveyId = 5,
            Name = "Pulse",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = subTypeId,
            SurveyAssignmentTypeId = assignmentCode,
            SurveyAnonymousTypeId = anonymousCode
        };
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(current);
        return current;
    }

    private void SetActivity(bool assigned, bool answered)
    {
        _activity.Add(new SurveyActivity { SurveyId = 5, IsAssigned = assigned, IsAnswered = answered });
    }

    private void VerifyNothingDeleted()
    {
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNothingAdded()
    {
        _repository.Verify(r => r.AddAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNothingUpdated()
    {
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
