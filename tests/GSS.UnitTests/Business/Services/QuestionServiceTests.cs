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
public class QuestionServiceTests
{
    private const int TextBoxType = 46;
    private const int SingleCheckBoxType = 66;
    private const int DropDownType = 40;
    private const int RadioType = 41;

    private readonly Mock<IQuestionRepository> _repository = new();
    private readonly Mock<IResponseRepository> _responses = new();
    private readonly Mock<IQuestionResponseRepository> _questionResponses = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly QuestionService _service;

    /// <summary>The surveys the questions are on; tests add to it.</summary>
    private readonly List<SurveyUsage> _usages = [];

    public QuestionServiceTests()
    {
        _service = new QuestionService(
            _repository.Object, _responses.Object, _questionResponses.Object, _unitOfWork.Object, NullLogger<QuestionService>.Instance);
        _repository.Setup(r => r.GetQuestionTypesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new QuestionType { CodeId = TextBoxType, Name = "Text Box" },
                new QuestionType { CodeId = SingleCheckBoxType, Name = "Single Checkbox" },
                new QuestionType { CodeId = DropDownType, Name = "Drop Down" },
                new QuestionType { CodeId = RadioType, Name = "Multiple Radio Button" }
            ]);
        _repository.Setup(r => r.ExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Question { QuestionId = 7, Name = "Age?", QuestionTypeId = TextBoxType, DepartmentId = 30 });
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _usages.Where(u => ids.Contains(u.UsedId)).ToList());
        _repository.Setup(r => r.FindIdsWithActiveSurveyTemplatesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.AddAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()))
            .Callback<Question, CancellationToken>((e, _) => e.QuestionId = 7)
            .ReturnsAsync((Question e, CancellationToken _) => e);
        _responses.Setup(r => r.AddAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()))
            .Callback<Response, CancellationToken>((e, _) => e.ResponseId = e.Name == "Checked" ? 100 : 101)
            .ReturnsAsync((Response e, CancellationToken _) => e);
    }

    private IReadOnlyList<QuestionResponse> SetupLinked(int questionTypeId)
    {
        _repository.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Question { QuestionId = 7, Name = "Age?", QuestionTypeId = questionTypeId, DepartmentId = 30 });
        IReadOnlyList<QuestionResponse> links = [new() { QuestionResponseId = 1, QuestionId = 7, ResponseId = 9, DisplayOrder = 1 }];
        _questionResponses.Setup(r => r.GetByQuestionAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(links);
        return links;
    }

    private void VerifyResponsesUntouched()
    {
        _questionResponses.Verify(
            r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
        _questionResponses.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_Valid_ReturnsDtoWithTheNewIdentity()
    {
        var result = await _service.CreateAsync(new CreateQuestionDto { Name = "Age?", QuestionTypeId = TextBoxType, DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new QuestionDto { QuestionId = 7, Name = "Age?", QuestionTypeId = TextBoxType, DepartmentId = 30 });
    }

    [Fact]
    public async Task UpdateAsync_NewTypeForAQuestionOnASurvey_IsAConflict()
    {
        _usages.Add(Usage(surveyId: 5, "Pulse", department: 30));

        var result = await _service.UpdateAsync(7, new UpdateQuestionDto { QuestionTypeId = SingleCheckBoxType });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The type of a Question used by surveys can't be changed.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NewTypeForAQuestionOnNoSurvey_Succeeds()
    {
        var result = await _service.UpdateAsync(7, new UpdateQuestionDto { QuestionTypeId = SingleCheckBoxType });

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_NewDepartmentForAQuestionOnASurvey_IsAConflict()
    {
        _usages.Add(Usage(surveyId: 5, "Pulse", department: 30));

        var result = await _service.UpdateAsync(7, new UpdateQuestionDto { DepartmentId = 31 });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The Department of a Question used by surveys can't be changed.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NewDepartmentForAQuestionOnNoSurvey_Succeeds()
    {
        var result = await _service.UpdateAsync(7, new UpdateQuestionDto { DepartmentId = 31 });

        result.IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(TextBoxType, 30)]
    public async Task UpdateAsync_NewTextForAQuestionOnASurvey_KeepingTypeAndDepartment_Succeeds(int? sentType, int? sentDepartment)
    {
        _usages.Add(Usage(surveyId: 5, "Pulse", department: 30));

        var result = await _service.UpdateAsync(
            7, new UpdateQuestionDto { Name = "How old are you?", QuestionTypeId = sentType, DepartmentId = sentDepartment });

        result.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.UpdateAsync(It.Is<Question>(q => q.Name == "How old are you?"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetSurveysAsync_NamesTheSurveysOfTheDepartments_AndCountsTheRest()
    {
        _usages.AddRange(
        [
            Usage(surveyId: 5, "Pulse", department: 30, isActive: true),
            Usage(surveyId: 6, "Elsewhere", department: 99),
            Usage(surveyId: 8, "Safety", department: 31)
        ]);

        var result = await _service.GetSurveysAsync(7, [30, 31]);

        result.Surveys.Select(s => (s.SurveyId, s.Name, s.IsActive)).Should().Equal((5, "Pulse", true), (8, "Safety", false));
        result.OtherSurveyCount.Should().Be(1);
    }

    [Fact]
    public async Task GetSurveysAsync_OnNoSurvey_IsEmpty()
    {
        var result = await _service.GetSurveysAsync(7, [30]);

        result.Surveys.Should().BeEmpty();
        result.OtherSurveyCount.Should().Be(0);
    }

    [Fact]
    public async Task CreateAsync_UnknownQuestionType_IsInvalid()
    {
        var result = await _service.CreateAsync(new CreateQuestionDto { Name = "Age?", QuestionTypeId = 999, DepartmentId = 30 });

        result.IsSuccess.Should().BeFalse();
        result.IsConflict.Should().BeFalse();
        _repository.Verify(r => r.AddAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_DuplicateInDepartmentAndType_IsAConflict()
    {
        _repository.Setup(r => r.ExistsAsync("Age?", 30, TextBoxType, 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateAsync(new CreateQuestionDto { Name = "Age?", QuestionTypeId = TextBoxType, DepartmentId = 30 });

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.AddAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullFields_KeepTheCurrentValues()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Question { QuestionId = 5, DepartmentId = 30, QuestionTypeId = TextBoxType, Name = "Age?" });

        var result = await _service.UpdateAsync(5, new UpdateQuestionDto { DepartmentId = 31 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new QuestionDto { QuestionId = 5, DepartmentId = 31, QuestionTypeId = TextBoxType, Name = "Age?" });
        _repository.Verify(r => r.ExistsAsync("Age?", 31, TextBoxType, 5, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithTranslations_StoresTheLegacyJson()
    {
        var result = await _service.CreateAsync(new CreateQuestionDto
        {
            Name = "Age?",
            QuestionTypeId = TextBoxType,
            DepartmentId = 30,
            Translations = new Dictionary<string, QuestionTranslationDto> { ["gu"] = new() { Name = "ઉંમર?" } }
        });

        result.Value!.Translations!["gu"].Name.Should().Be("ઉંમર?");
        _repository.Verify(r => r.AddAsync(It.Is<Question>(e => e.LanguageMetadata!.Contains("\"Name\"")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_NullTranslationsKeepThem_EmptyOnesClearThem()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Question { QuestionId = 5, DepartmentId = 30, QuestionTypeId = TextBoxType, Name = "Age?", LanguageMetadata = "{\"gu\":{\"Name\":\"x\"}}" });

        var kept = await _service.UpdateAsync(5, new UpdateQuestionDto { Name = "Age??" });
        kept.Value!.Translations!["gu"].Name.Should().Be("x");

        var cleared = await _service.UpdateAsync(5, new UpdateQuestionDto { Translations = new Dictionary<string, QuestionTranslationDto>() });
        cleared.Value!.Translations.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_UsedBySurveyTemplates_IsAConflict()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Question { QuestionId = 5, DepartmentId = 30, QuestionTypeId = TextBoxType, Name = "Age?" });
        _repository.Setup(r => r.FindIdsWithActiveSurveyTemplatesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().StartWith("Questions used by active Survey Templates can't be deleted.");
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_OffEverySurvey_ButWithCollectedAnswers_IsAConflict()
    {
        _usages.Add(Usage(surveyId: 5, "Pulse", department: 30));

        var result = await _service.DeleteAsync(7);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().StartWith("Questions with collected answers can't be deleted.");
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Question>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAsync_NoSurveyUses_Deletes()
    {
        var result = await _service.DeleteAsync(7);

        result.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.DeleteAsync(It.Is<Question>(q => q.QuestionId == 7), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(DropDownType, TextBoxType)]
    [InlineData(SingleCheckBoxType, DropDownType)]
    [InlineData(SingleCheckBoxType, TextBoxType)]
    public async Task UpdateWithOptionsAsync_ResponsesThatDoNotFitTheNewType_AreRemoved(int from, int to)
    {
        var links = SetupLinked(from);

        var result = await _service.UpdateWithOptionsAsync(7, new UpdateQuestionDto { QuestionTypeId = to });

        result.IsSuccess.Should().BeTrue();
        _questionResponses.Verify(r => r.DeleteRangeAsync(links, It.IsAny<CancellationToken>()), Times.Once);
        _questionResponses.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(TextBoxType)]
    [InlineData(DropDownType)]
    public async Task UpdateWithOptionsAsync_ToSingleCheckBox_ReplacesTheResponsesWithTheFixedOptions(int from)
    {
        var links = SetupLinked(from);
        IReadOnlyList<QuestionResponse>? added = null;
        _questionResponses.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<QuestionResponse>, CancellationToken>((l, _) => added = l)
            .Returns(Task.CompletedTask);

        var result = await _service.UpdateWithOptionsAsync(
            7, new UpdateQuestionDto { QuestionTypeId = SingleCheckBoxType, DepartmentId = 40 });

        result.IsSuccess.Should().BeTrue();
        _questionResponses.Verify(r => r.DeleteRangeAsync(links, It.IsAny<CancellationToken>()), Times.Once);
        added!.Select(l => (l.QuestionId, l.ResponseId, l.DisplayOrder)).Should().Equal((7, 100, 1), (7, 101, 2));
        _responses.Verify(r => r.FindByNameAsync("Checked", 40, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateWithOptionsAsync_MovingAListQuestion_RemovesItsResponses()
    {
        // The responses belong to the old department, and a question offers only its own department's responses.
        var links = SetupLinked(DropDownType);

        var result = await _service.UpdateWithOptionsAsync(7, new UpdateQuestionDto { DepartmentId = 31 });

        result.IsSuccess.Should().BeTrue();
        _questionResponses.Verify(r => r.DeleteRangeAsync(links, It.IsAny<CancellationToken>()), Times.Once);
        _questionResponses.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateWithOptionsAsync_MovingASingleCheckBox_LinksTheNewDepartmentsFixedOptions()
    {
        var links = SetupLinked(SingleCheckBoxType);
        IReadOnlyList<QuestionResponse>? added = null;
        _questionResponses.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<QuestionResponse>, CancellationToken>((l, _) => added = l)
            .Returns(Task.CompletedTask);

        var result = await _service.UpdateWithOptionsAsync(7, new UpdateQuestionDto { DepartmentId = 31 });

        result.IsSuccess.Should().BeTrue();
        _questionResponses.Verify(r => r.DeleteRangeAsync(links, It.IsAny<CancellationToken>()), Times.Once);
        added!.Select(l => (l.QuestionId, l.ResponseId, l.DisplayOrder)).Should().Equal((7, 100, 1), (7, 101, 2));
        _responses.Verify(r => r.FindByNameAsync("Unchecked", 31, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateWithOptionsAsync_SameDepartment_KeepsTheResponses()
    {
        SetupLinked(DropDownType);

        var result = await _service.UpdateWithOptionsAsync(7, new UpdateQuestionDto { Name = "Age now?", DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        VerifyResponsesUntouched();
    }

    [Fact]
    public async Task UpdateWithOptionsAsync_BetweenListTypes_KeepsTheResponses()
    {
        SetupLinked(DropDownType);

        var result = await _service.UpdateWithOptionsAsync(7, new UpdateQuestionDto { QuestionTypeId = RadioType });

        result.IsSuccess.Should().BeTrue();
        VerifyResponsesUntouched();
    }

    [Fact]
    public async Task UpdateWithOptionsAsync_SameType_KeepsTheResponses()
    {
        SetupLinked(SingleCheckBoxType);

        var result = await _service.UpdateWithOptionsAsync(
            7, new UpdateQuestionDto { Name = "Agree now?", QuestionTypeId = SingleCheckBoxType });

        result.IsSuccess.Should().BeTrue();
        VerifyResponsesUntouched();
    }

    [Fact]
    public async Task UpdateWithOptionsAsync_RefusedRetype_KeepsTheResponses()
    {
        SetupLinked(DropDownType);
        _usages.Add(Usage(surveyId: 5, "Pulse", department: 30));

        var result = await _service.UpdateWithOptionsAsync(7, new UpdateQuestionDto { QuestionTypeId = TextBoxType });

        result.IsConflict.Should().BeTrue();
        VerifyResponsesUntouched();
    }

    [Fact]
    public async Task CreateWithOptionsAsync_OtherType_CreatesNoOptions()
    {
        var result = await _service.CreateWithOptionsAsync(new CreateQuestionDto { Name = "Age?", QuestionTypeId = TextBoxType, DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
        _questionResponses.Verify(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateWithOptionsAsync_SingleCheckBox_CreatesCheckedAndUncheckedInOneTransaction()
    {
        IReadOnlyList<QuestionResponse>? links = null;
        _questionResponses.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<QuestionResponse>, CancellationToken>((l, _) => links = l)
            .Returns(Task.CompletedTask);

        var result = await _service.CreateWithOptionsAsync(new CreateQuestionDto { Name = "Agree?", QuestionTypeId = SingleCheckBoxType, DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        links.Should().NotBeNull();
        links!.Select(l => (l.QuestionId, l.ResponseId, l.DisplayOrder)).Should().Equal((7, 100, 1), (7, 101, 2));
        _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateWithOptionsAsync_SingleCheckBox_ReusesAnExistingResponse()
    {
        _responses.Setup(r => r.FindByNameAsync("Checked", 30, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Response { ResponseId = 55, Name = "Checked", DepartmentId = 30 });

        await _service.CreateWithOptionsAsync(new CreateQuestionDto { Name = "Agree?", QuestionTypeId = SingleCheckBoxType, DepartmentId = 30 });

        _responses.Verify(r => r.AddAsync(It.Is<Response>(e => e.Name == "Checked"), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.AddAsync(It.Is<Response>(e => e.Name == "Unchecked"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateWithOptionsAsync_InsideAnOpenTransaction_JoinsItWithoutBeginningAnother()
    {
        _unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        var result = await _service.CreateWithOptionsAsync(new CreateQuestionDto { Name = "Agree?", QuestionTypeId = SingleCheckBoxType, DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        _unitOfWork.Verify(u => u.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>(), It.IsAny<CancellationToken>()), Times.Never);
        _unitOfWork.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _questionResponses.Verify(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateWithOptionsAsync_SingleCheckBoxDuplicate_RollsBackWithoutOptions()
    {
        _repository.Setup(r => r.ExistsAsync("Agree?", 30, SingleCheckBoxType, 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateWithOptionsAsync(new CreateQuestionDto { Name = "Agree?", QuestionTypeId = SingleCheckBoxType, DepartmentId = 30 });

        result.IsConflict.Should().BeTrue();
        _unitOfWork.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        _questionResponses.Verify(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<QuestionResponse>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static SurveyUsage Usage(int surveyId, string name, int department, bool isActive = false)
    {
        return new SurveyUsage
        {
            UsedId = 7,
            SurveyId = surveyId,
            SurveyName = name,
            DepartmentId = department,
            IsActive = isActive
        };
    }
}
