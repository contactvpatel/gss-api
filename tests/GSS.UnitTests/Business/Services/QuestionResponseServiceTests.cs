using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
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
public class QuestionResponseServiceTests
{
    private const int DropDownType = 1;
    private const int TextBoxType = 2;

    private readonly Mock<IQuestionResponseRepository> _links = new();
    private readonly Mock<IQuestionRepository> _questions = new();
    private readonly Mock<IResponseRepository> _responses = new();
    private readonly QuestionResponseService _service;

    /// <summary>The surveys that hold the questions' responses; tests add to it.</summary>
    private readonly List<SurveyUsage> _usages = [];

    public QuestionResponseServiceTests()
    {
        // Active transaction: the operation runs inline and the owner (not under test) decides its fate.
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new QuestionResponseService(_links.Object, _questions.Object, _responses.Object, unitOfWork.Object, NullLogger<QuestionResponseService>.Instance);

        _questions.Setup(q => q.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Question { QuestionId = 5, Name = "Pick one", DepartmentId = 30, QuestionTypeId = DropDownType });
        _questions.Setup(q => q.GetByIdAsync(6, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Question { QuestionId = 6, DepartmentId = 30, QuestionTypeId = TextBoxType });
        _questions.Setup(q => q.GetQuestionTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new QuestionType { CodeId = DropDownType, Name = "Drop Down" },
            new QuestionType { CodeId = TextBoxType, Name = "Text Box" }
        ]);
        _responses.Setup(r => r.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Response { ResponseId = 10, DepartmentId = 30, Name = "Yes" },
            new Response { ResponseId = 11, DepartmentId = 30, Name = "No" },
            new Response { ResponseId = 12, DepartmentId = 30, Name = "N/A" }
        ]);
        _questions.Setup(q => q.LockAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _links.Setup(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _links.Setup(l => l.UpdateRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _questions.Setup(q => q.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _usages.Where(u => ids.Contains(u.UsedId)).ToList());
        _questions.Setup(q => q.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Question { QuestionId = 5, Name = "Pick one", DepartmentId = 30, QuestionTypeId = DropDownType },
            new Question { QuestionId = 8, Name = "Pick more", DepartmentId = 30, QuestionTypeId = DropDownType }
        ]);
    }

    [Fact]
    public async Task CreateAsync_Valid_AddsLinksInTheOrderSent()
    {
        // Empty before the write; the answer is read back after it.
        _links.SetupSequence(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync([])
            .ReturnsAsync(
            [
                new QuestionResponse { QuestionResponseId = 1, QuestionId = 5, ResponseId = 11, DisplayOrder = 1 },
                new QuestionResponse { QuestionResponseId = 2, QuestionId = 5, ResponseId = 10, DisplayOrder = 2 }
            ]);

        var result = await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [11, 10] });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Match<QuestionResponseDto>(d => d.Question == "Pick one" && d.QuestionType == "Drop Down" && d.DepartmentId == 30
            && d.ResponseIds.SequenceEqual(new[] { 11, 10 }) && d.ResponseNames.SequenceEqual(new[] { "No", "Yes" }));
        _links.Verify(l => l.AddRangeAsync(
            It.Is<IReadOnlyList<QuestionResponse>>(x => x.Count == 2
                && x[0].ResponseId == 11 && x[0].DisplayOrder == 1
                && x[1].ResponseId == 10 && x[1].DisplayOrder == 2),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_LocksTheQuestionBeforeLookingForResponses()
    {
        // Two creates at once would otherwise both see none and both insert, linking each response twice.
        List<string> calls = [];
        _questions.Setup(q => q.LockAsync(5, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);
        _links.Setup(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>())).Callback(() => calls.Add("read")).ReturnsAsync([]);

        await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [10] });

        calls.Should().StartWith(["lock", "read"]);
    }

    [Fact]
    public async Task WritesToAQuestionDeletedMeanwhile_AreNotFound_AndWriteNothing()
    {
        _questions.Setup(q => q.LockAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        Links(10);

        (await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [11] })).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [11] })).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(5)).IsNotFound.Should().BeTrue();

        VerifyNothingWritten();
    }

    [Fact]
    public async Task CreateAsync_QuestionAlreadyHasResponses_IsAConflict()
    {
        _links.Setup(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new QuestionResponse { QuestionResponseId = 1, QuestionId = 5, ResponseId = 10, DisplayOrder = 1 }]);

        var result = await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [11] });

        result.IsConflict.Should().BeTrue();
        _links.Verify(l => l.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_TypeWithoutOptions_Fails()
    {
        var result = await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 6, ResponseIds = [10] });

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
    }

    [Fact]
    public async Task CreateAsync_ResponseOfAnotherDepartment_Fails()
    {
        var result = await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [10, 99] });

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("99");
    }

    [Fact]
    public async Task CreateAsync_UnknownQuestion_IsNotFound()
    {
        var result = await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 404, ResponseIds = [10] });

        result.IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_ReplacesTheSet_RemovesReordersAndAdds()
    {
        QuestionResponse keep = new() { QuestionResponseId = 1, QuestionId = 5, ResponseId = 10, DisplayOrder = 1 };
        QuestionResponse drop = new() { QuestionResponseId = 2, QuestionId = 5, ResponseId = 11, DisplayOrder = 2 };
        _links.Setup(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync([keep, drop]);
        _links.Setup(l => l.UpdateRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

        // 12 is new and first, 10 moves from position 1 to 2, 11 is left out.
        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [12, 10] });

        result.IsSuccess.Should().BeTrue();
        _links.Verify(l => l.DeleteRangeAsync(It.Is<IReadOnlyList<QuestionResponse>>(x => x.Single() == drop), It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(l => l.UpdateRangeAsync(It.Is<IReadOnlyList<QuestionResponse>>(x => x.Single() == keep && keep.DisplayOrder == 2), It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(l => l.AddRangeAsync(
            It.Is<IReadOnlyList<QuestionResponse>>(x => x.Single().ResponseId == 12 && x.Single().DisplayOrder == 1),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_QuestionWithoutResponses_IsNotFound()
    {
        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [10] });

        result.IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_RemovesEveryLink_AndSucceedsWhenThereAreNone()
    {
        QuestionResponse link = new() { QuestionResponseId = 1, QuestionId = 5, ResponseId = 10, DisplayOrder = 1 };
        _links.Setup(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync([link]);
        _links.Setup(l => l.GetByQuestionAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        (await _service.DeleteAsync(5)).IsSuccess.Should().BeTrue();
        (await _service.DeleteAsync(7)).IsSuccess.Should().BeTrue();

        _links.Verify(l => l.DeleteRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(new[] { 10 })]
    [InlineData(new[] { 10, 12 })]
    public async Task UpdateAsync_RemovingAResponseOfAQuestionSurveysUse_IsAConflict_AndWritesNothing(int[] sent)
    {
        Links(10, 11);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = sent });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Responses of a Question that surveys use can't be removed.");
        VerifyNothingWritten();
    }

    [Fact]
    public async Task UpdateAsync_AddingAndReorderingForAQuestionSurveysUse_IsSaved()
    {
        Links(10, 11);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [11, 10, 12] });

        result.IsSuccess.Should().BeTrue();
        _links.Verify(l => l.AddRangeAsync(
            It.Is<IReadOnlyList<QuestionResponse>>(x => x.Count == 1 && x[0].ResponseId == 12), It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(l => l.DeleteRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_ALinkToAResponseThatIsGone_DoesNotBlockTheSave()
    {
        // 99 is no active response of the department: the caller is never shown it, so cannot send it back.
        Links(10, 99);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [10, 12] });

        result.IsSuccess.Should().BeTrue();
        _links.Verify(l => l.DeleteRangeAsync(
            It.Is<IReadOnlyList<QuestionResponse>>(x => x.Count == 1 && x[0].ResponseId == 99), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_AResponseLinkedTwice_KeepsTheFirstLink_EvenForAQuestionSurveysUse()
    {
        // Two creates at once, or the GSS web app, may have linked 10 twice; dropping the repeat takes nothing away.
        Links(10, 11, 10);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [10, 11] });

        result.IsSuccess.Should().BeTrue();
        _links.Verify(l => l.DeleteRangeAsync(
            It.Is<IReadOnlyList<QuestionResponse>>(x => x.Count == 1 && x[0].QuestionResponseId == 3), It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(l => l.UpdateRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
        _links.Verify(l => l.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_LeavingOutAResponseLinkedTwice_StillRemovesIt()
    {
        Links(10, 11, 10);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [11] });

        result.IsConflict.Should().BeTrue();
        VerifyNothingWritten();
    }

    [Fact]
    public async Task GetByQuestionAsync_AResponseLinkedTwice_IsShownOnce()
    {
        Links(11, 10, 11);

        var result = await _service.GetByQuestionAsync(5);

        result.Value!.ResponseIds.Should().Equal(11, 10);
        result.Value.ResponseNames.Should().Equal("No", "Yes");
    }

    [Fact]
    public async Task DeleteAsync_OfAQuestionSurveysUse_IsAConflict()
    {
        Links(10);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Responses of a Question that surveys use can't be removed.");
        VerifyNothingWritten();
    }

    [Fact]
    public async Task DeleteAsync_OfOnlyLinksToResponsesThatAreGone_Succeeds()
    {
        Links(99);
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        (await _service.DeleteAsync(5)).IsSuccess.Should().BeTrue();

        _links.Verify(l => l.DeleteRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetSurveysAsync_NamesTheSurveysOfTheDepartments_AndCountsTheRest()
    {
        _usages.AddRange(
        [
            Usage(surveyId: 1, "Health", department: 30, isActive: true),
            Usage(surveyId: 2, "Elsewhere", department: 99)
        ]);

        var result = await _service.GetSurveysAsync(5, [30]);

        result.Surveys.Select(s => (s.SurveyId, s.Name, s.IsActive)).Should().Equal((1, "Health", true));
        result.OtherSurveyCount.Should().Be(1);
    }

    [Fact]
    public async Task GetByDepartmentsAsync_GroupsLinksPerQuestion_InDisplayOrder()
    {
        _links.Setup(l => l.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new QuestionResponse { QuestionResponseId = 1, QuestionId = 5, ResponseId = 10, DisplayOrder = 2 },
            new QuestionResponse { QuestionResponseId = 2, QuestionId = 5, ResponseId = 11, DisplayOrder = 1 },
            new QuestionResponse { QuestionResponseId = 3, QuestionId = 8, ResponseId = 12, DisplayOrder = 1 }
        ]);

        var result = await _service.GetByDepartmentsAsync([30]);

        result.Should().HaveCount(2);
        result[0].Should().Match<QuestionResponseDto>(d => d.QuestionId == 5 && d.Question == "Pick one" && d.QuestionType == "Drop Down"
            && d.DepartmentId == 30 && d.ResponseIds.SequenceEqual(new[] { 11, 10 }) && d.ResponseNames.SequenceEqual(new[] { "No", "Yes" }));
        result[1].ResponseNames.Should().Equal("N/A");
    }

    [Fact]
    public async Task OnlyLinksToResponsesThatAreGone_CountAsNoResponses()
    {
        // 99 is no active response of the department: never shown, so the question reads as having none.
        Links(99);

        (await _service.GetByQuestionAsync(5)).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(5, new UpdateQuestionResponseDto { ResponseIds = [10] })).IsNotFound.Should().BeTrue();
        VerifyNothingWritten();
    }

    [Fact]
    public async Task CreateAsync_WhenOnlyLinksToResponsesThatAreGoneRemain_ReplacesThem()
    {
        QuestionResponse gone = new() { QuestionResponseId = 1, QuestionId = 5, ResponseId = 99, DisplayOrder = 1 };
        _links.SetupSequence(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync([gone])
            .ReturnsAsync([gone, new QuestionResponse { QuestionResponseId = 2, QuestionId = 5, ResponseId = 10, DisplayOrder = 1 }]);

        var result = await _service.CreateAsync(new CreateQuestionResponseDto { QuestionId = 5, ResponseIds = [10] });

        result.IsSuccess.Should().BeTrue();
        result.Value!.ResponseIds.Should().Equal(10);
        _links.Verify(l => l.DeleteRangeAsync(It.Is<IReadOnlyList<QuestionResponse>>(x => x.Single() == gone), It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(l => l.AddRangeAsync(
            It.Is<IReadOnlyList<QuestionResponse>>(x => x.Single().ResponseId == 10), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetByDepartmentsAsync_ShowsOnlyResponsesOfTheQuestionsDepartment()
    {
        // 13 moved to department 31, also one of the caller's: question 5 of department 30 can't offer it.
        _responses.Setup(r => r.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Response { ResponseId = 10, DepartmentId = 30, Name = "Yes" },
            new Response { ResponseId = 13, DepartmentId = 31, Name = "Moved" }
        ]);
        _links.Setup(l => l.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new QuestionResponse { QuestionResponseId = 1, QuestionId = 5, ResponseId = 10, DisplayOrder = 1 },
            new QuestionResponse { QuestionResponseId = 2, QuestionId = 5, ResponseId = 13, DisplayOrder = 2 },
            new QuestionResponse { QuestionResponseId = 3, QuestionId = 8, ResponseId = 13, DisplayOrder = 1 }
        ]);

        var result = await _service.GetByDepartmentsAsync([30, 31]);

        result.Should().ContainSingle().Which.ResponseIds.Should().Equal(10);
    }

    /// <summary>Question 5 offers the responses, in this order.</summary>
    private void Links(params int[] responseIds)
    {
        _links.Setup(l => l.GetByQuestionAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(
            () => [.. responseIds.Select((id, i) => new QuestionResponse { QuestionResponseId = i + 1, QuestionId = 5, ResponseId = id, DisplayOrder = i + 1 })]);
    }

    private void VerifyNothingWritten()
    {
        _links.Verify(l => l.DeleteRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
        _links.Verify(l => l.UpdateRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
        _links.Verify(l => l.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static SurveyUsage Usage(int surveyId, string name, int department, bool isActive = false)
    {
        return new SurveyUsage
        {
            UsedId = 5,
            SurveyId = surveyId,
            SurveyName = name,
            DepartmentId = department,
            IsActive = isActive
        };
    }
}
