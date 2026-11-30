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
public class SurveyQuestionServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyTemplateRepository> _templates = new();
    private readonly Mock<ISurveyTemplateRegularExpressionRepository> _links = new();
    private readonly Mock<IRegularExpressionRepository> _expressions = new();
    private readonly Mock<ISectionRepository> _sections = new();
    private readonly SurveyQuestionService _service;

    /// <summary>The survey's question rows as stored; tests add to it.</summary>
    private readonly List<SurveyTemplate> _stored = [];
    private readonly List<SurveyTemplateRegularExpression> _storedLinks = [];
    private readonly List<RegularExpression> _activeExpressions = [];
    private readonly List<SurveyQuestionInfo> _questions = [];
    private readonly List<QuestionOption> _options = [];

    public SurveyQuestionServiceTests()
    {
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, DepartmentId = Department });
        _templates.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _stored.Where(t => !t.IsDeleted)]);
        _templates.Setup(r => r.GetQuestionInfosAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _questions.Where(q => ids.Contains(q.QuestionId)).ToList());
        _templates.Setup(r => r.GetQuestionOptionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _options.Where(o => ids.Contains(o.QuestionId)).ToList());
        _links.Setup(r => r.GetByTemplatesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _storedLinks.Where(l => ids.Contains(l.SurveyTemplateId)).ToList());
        _expressions.Setup(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _activeExpressions.Where(e => ids.Contains(e.Id)).ToList());

        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _templates.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, CancellationToken _) => _stored.SingleOrDefault(t => t.Id == id && !t.IsDeleted));
        _templates.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<SurveyTemplate>, CancellationToken>((added, _) =>
            {
                for (int i = 0; i < added.Count; i++)
                {
                    added[i].SurveyTemplateId = 500 + i;
                }
            })
            .Returns(Task.CompletedTask);
        _templates.Setup(r => r.UpdateSettingsAsync(It.IsAny<SurveyTemplate>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _templates.Setup(r => r.FindRuleNamesUsingQuestionAsync(SurveyId, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _links.Setup(r => r.UpdateRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplateRegularExpression>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _sections.Setup(r => r.IsInDepartmentsAsync(12, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _sections.Setup(r => r.GetByDepartmentsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Section { SectionId = 12, DepartmentId = Department }]);
        _templates.Setup(r => r.UpdateOrderAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _templates.Setup(r => r.UpdateLayoutAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyQuestionService(
            _surveys.Object, _templates.Object, _links.Object, _expressions.Object, _sections.Object, unitOfWork.Object,
            NullLogger<SurveyQuestionService>.Instance);
    }

    [Fact]
    public async Task GetAvailableAsync_MissingSurvey_IsNotFound()
    {
        (await _service.GetAvailableAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetAvailableAsync_UsesTheSurveysDepartment_AndAttachesResponsesInOrder()
    {
        _templates.Setup(r => r.GetAvailableQuestionsAsync(SurveyId, Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Question(8, "Ektana"), Question(9, "Name")]);
        _options.AddRange([Option(8, 1, "Yes", 1), Option(8, 2, "No", 2)]);

        var result = await _service.GetAvailableAsync(SurveyId);

        result.Value.Select(q => (q.QuestionId, q.Name)).Should().Equal((8, "Ektana"), (9, "Name"));
        result.Value[0].QuestionTypeName.Should().Be("Drop Down");
        result.Value[0].Responses.Select(r => (r.ResponseId, r.Name, r.DisplayOrder)).Should().Equal((1, "Yes", 1), (2, "No", 2));
        result.Value[1].Responses.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_ReturnsLayoutOrder_WithOneBasedRows()
    {
        AddStored(103, 8, order: 3);
        AddStored(102, 9, order: 2, layoutRow: 1);
        AddStored(101, 8, order: 1, layoutRow: 1);

        var result = await _service.GetAsync(SurveyId);

        result.Value.Select(q => (q.SurveyTemplateId, q.Row)).Should().Equal((101, 1), (102, 1), (103, 2));
    }

    [Fact]
    public async Task GetAsync_AttachesTheQuestionResponsesAndValidations()
    {
        var stored = AddStored(101, 8, order: 1);
        stored.IsMandatory = true;
        stored.Remarks = "note";
        stored.SectionId = 12;
        _questions.Add(Question(8, "Ektana"));
        _options.Add(Option(8, 1, "Yes", 1));
        _storedLinks.Add(Link(201, 101, 71, "Digits only"));
        _storedLinks.Add(Link(202, 101, 72, "Gone"));
        _activeExpressions.Add(new RegularExpression { RegularExpressionId = 71, Name = "digits", Pattern = "^[0-9]+$" });

        var question = (await _service.GetAsync(SurveyId)).Value.Single();

        question.Name.Should().Be("Ektana");
        question.QuestionTypeName.Should().Be("Drop Down");
        question.IsMandatory.Should().BeTrue();
        question.Remarks.Should().Be("note");
        question.SectionId.Should().Be(12);
        question.Responses.Should().ContainSingle().Which.Name.Should().Be("Yes");
        question.Validations.Select(v => (v.SurveyTemplateRegularExpressionId, v.RegularExpressionId, v.Name, v.Pattern, v.ValidationMessage))
            .Should().Equal((201, 71, "digits", "^[0-9]+$", "Digits only"), (202, 72, "", "", "Gone"));
    }

    [Fact]
    public async Task GetAsync_GivesTheQuestionAndOptionTranslations_NullWhenNone()
    {
        AddStored(101, 8, order: 1);
        AddStored(102, 9, order: 2);
        _questions.Add(Question(8, "Attended?", languageMetadata: """{"gu":{"Name":"હાજર?"}}"""));
        _questions.Add(Question(9, "Notes", languageMetadata: "not json"));
        _options.Add(Option(8, 1, "Yes", 1, """{"gu":{"Name":"હા"}}"""));
        _options.Add(Option(8, 2, "No", 2));

        var questions = (await _service.GetAsync(SurveyId)).Value;

        questions[0].Translations!["gu"].Name.Should().Be("હાજર?");
        questions[0].Responses[0].Translations!["gu"].Name.Should().Be("હા");
        questions[0].Responses[1].Translations.Should().BeNull();
        questions[1].Translations.Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_NoQuestions_IsEmpty()
    {
        (await _service.GetAsync(SurveyId)).Value.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_QueriesEachRepositoryOnce()
    {
        AddStored(101, 8, order: 1);
        AddStored(102, 9, order: 2);
        AddStored(103, 10, order: 3);

        await _service.GetAsync(SurveyId);

        _templates.Verify(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()), Times.Once);
        _templates.Verify(r => r.GetQuestionInfosAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
        _templates.Verify(r => r.GetQuestionOptionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(r => r.GetByTemplatesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
        _expressions.Verify(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_AppendsInRequestOrder_Optional_NotConditional_NoLayoutRow()
    {
        AddStored(101, 8, order: 7, layoutRow: 1);
        _questions.AddRange([Question(8, "a"), Question(9, "b"), Question(10, "c")]);

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [10, 9], SectionId = 12 });

        result.IsSuccess.Should().BeTrue();
        _templates.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyTemplate>>(added =>
                added.Select(t => t.QuestionId).SequenceEqual(new[] { 10, 9 })
                && added.Select(t => t.QuestionOrder).SequenceEqual(new[] { 8, 9 })
                && added.All(t => t.SurveyId == SurveyId && !t.IsMandatory && !t.IsConditional && t.LayoutRow == null && t.SectionId == 12)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_ReturnsOnlyTheAddedQuestions_WithTheirRows()
    {
        AddStored(101, 8, order: 1);
        _questions.AddRange([Question(8, "a"), Question(9, "b")]);

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [9] });

        result.Value.Select(q => (q.SurveyTemplateId, q.QuestionId, q.Row)).Should().Equal((500, 9, 2));
    }

    [Fact]
    public async Task AddAsync_IntoASectionThatIsNotLast_KeepsTheSectionTogether()
    {
        AddStored(101, 8, order: 1).SectionId = 12;
        AddStored(102, 10, order: 2).SectionId = 14;
        _questions.AddRange([Question(8, "a"), Question(9, "b"), Question(10, "c")]);

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [9], SectionId = 12 });

        result.Value.Select(q => (q.QuestionId, q.Row)).Should().Equal((9, 2));
        _templates.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyTemplate>>(added => added.Single().QuestionOrder == 2), It.IsAny<CancellationToken>()), Times.Once);
        _templates.Verify(r => r.UpdateOrderAsync(
            It.Is<IReadOnlyList<SurveyTemplate>>(moved => moved.Single().Id == 102 && moved.Single().QuestionOrder == 3),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_WhenALaterQuestionWasRemovedMeanwhile_IsAConflict()
    {
        AddStored(101, 8, order: 1).SectionId = 12;
        AddStored(102, 10, order: 2).SectionId = 14;
        _questions.Add(Question(9, "b"));
        _templates.Setup(r => r.UpdateOrderAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [9], SectionId = 12 });

        result.IsConflict.Should().BeTrue();
        VerifyNothingAdded();
    }

    [Theory]
    [InlineData(999, false, Department)]
    [InlineData(9, true, Department)]
    [InlineData(9, false, 31)]
    public async Task AddAsync_UnknownDeletedOrOtherDepartmentQuestion_Fails(int requested, bool isDeleted, int departmentId)
    {
        _questions.Add(Question(9, "b", departmentId, isDeleted));

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [requested] });

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
        VerifyNothingAdded();
    }

    [Fact]
    public async Task AddAsync_QuestionAlreadyOnTheSurvey_IsAConflict()
    {
        AddStored(101, 8, order: 1);
        _questions.Add(Question(8, "a"));

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [8] });

        result.IsConflict.Should().BeTrue();
        VerifyNothingAdded();
    }

    [Fact]
    public async Task AddAsync_SectionNotOfTheDepartment_Fails()
    {
        _questions.Add(Question(9, "b"));

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [9], SectionId = 13 });

        result.IsFailure.Should().BeTrue();
        _sections.Verify(r => r.IsInDepartmentsAsync(13, new[] { Department }, It.IsAny<CancellationToken>()), Times.Once);
        VerifyNothingAdded();
    }

    [Fact]
    public async Task AddAsync_Beyond1000Questions_Fails()
    {
        for (int i = 0; i < 999; i++)
        {
            AddStored(1000 + i, 1000 + i, order: i + 1);
        }

        _questions.AddRange([Question(1, "a"), Question(2, "b")]);

        var result = await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [1, 2] });

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("1000");
        VerifyNothingAdded();
    }

    [Fact]
    public async Task Writes_OnAMissingSurvey_AreNotFound_AndWriteNothing()
    {
        _questions.Add(Question(9, "b"));

        (await _service.AddAsync(404, new AddSurveyQuestionsDto { QuestionIds = [9] })).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(404, 101, Settings())).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(404, 101)).IsNotFound.Should().BeTrue();
        VerifyNothingAdded();
    }

    [Fact]
    public async Task AddAsync_LocksBeforeReading()
    {
        List<string> calls = [];
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);
        _templates.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("read")).ReturnsAsync([]);
        _questions.Add(Question(9, "b"));

        await _service.AddAsync(SurveyId, new AddSurveyQuestionsDto { QuestionIds = [9] });

        calls.Should().StartWith(["lock", "read"]);
    }

    [Fact]
    public async Task UpdateAsync_TemplateOfAnotherSurvey_IsNotFound()
    {
        AddStored(101, 8, order: 1).SurveyId = 6;

        var result = await _service.UpdateAsync(SurveyId, 101, Settings());

        result.IsNotFound.Should().BeTrue();
        VerifyNoTemplateUpdate();
    }

    [Fact]
    public async Task UpdateAsync_ChangesTheSettings()
    {
        AddStored(101, 8, order: 1);

        var result = await _service.UpdateAsync(SurveyId, 101, new UpdateSurveyQuestionDto { IsMandatory = true, Remarks = "r", Validations = [] });

        result.IsSuccess.Should().BeTrue();
        _templates.Verify(r => r.UpdateSettingsAsync(
            It.Is<SurveyTemplate>(t => t.IsMandatory && t.Remarks == "r"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_AddsChangesAndRemovesValidations()
    {
        AddStored(101, 8, order: 1);
        _questions.Add(Question(8, "Name", typeName: "Text Box"));
        _storedLinks.AddRange([Link(201, 101, 71, "old"), Link(202, 101, 72, "same"), Link(203, 101, 73, "dropped")]);
        _activeExpressions.Add(new RegularExpression { RegularExpressionId = 74 });

        var result = await _service.UpdateAsync(SurveyId, 101, Settings((71, "new"), (72, "same"), (74, "added")));

        result.IsSuccess.Should().BeTrue();
        _links.Verify(r => r.UpdateRangeAsync(
            It.Is<IReadOnlyList<SurveyTemplateRegularExpression>>(l => l.Count == 1 && l[0].Id == 201 && l[0].ValidationMessage == "new"),
            It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(r => r.DeleteRangeAsync(
            It.Is<IReadOnlyList<SurveyTemplateRegularExpression>>(l => l.Count == 1 && l[0].Id == 203),
            It.IsAny<CancellationToken>()), Times.Once);
        _links.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyTemplateRegularExpression>>(l =>
                l.Count == 1 && l[0].SurveyTemplateId == 101 && l[0].RegularExpressionId == 74 && l[0].ValidationMessage == "added"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Drop Down")]
    [InlineData("Date")]
    public async Task UpdateAsync_NewValidationOnAQuestionThatIsNotTyped_FailsWithoutWriting(string type)
    {
        AddStored(101, 8, order: 1);
        _questions.Add(Question(8, "Colour", typeName: type));
        _activeExpressions.Add(new RegularExpression { RegularExpressionId = 74 });

        var result = await _service.UpdateAsync(SurveyId, 101, Settings((74, "added")));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Only a text question takes validations.");
        VerifyNoTemplateUpdate();
        VerifyNoLinkWrites();
    }

    [Fact]
    public async Task UpdateAsync_KeepsAnExistingValidationOfAQuestionThatIsNotTyped()
    {
        AddStored(101, 8, order: 1);
        _questions.Add(Question(8, "Colour"));
        _storedLinks.Add(Link(201, 101, 71, "old"));

        var result = await _service.UpdateAsync(SurveyId, 101, Settings((71, "new")));

        result.IsSuccess.Should().BeTrue("old data stays editable");
    }

    [Fact]
    public async Task UpdateAsync_NewValidationOnATextArea_IsSaved()
    {
        AddStored(101, 8, order: 1);
        _questions.Add(Question(8, "Notes", typeName: "Text Area (Multiline Text Box)"));
        _activeExpressions.Add(new RegularExpression { RegularExpressionId = 74 });

        (await _service.UpdateAsync(SurveyId, 101, Settings((74, "added")))).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_NewInactiveExpression_FailsWithoutWriting()
    {
        AddStored(101, 8, order: 1);
        _questions.Add(Question(8, "Name", typeName: "Text Box"));
        _storedLinks.Add(Link(201, 101, 71, "old"));

        var result = await _service.UpdateAsync(SurveyId, 101, Settings((75, "new")));

        result.IsFailure.Should().BeTrue();
        VerifyNoTemplateUpdate();
        _links.Verify(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplateRegularExpression>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_KeepsAnExistingLinkToADeletedExpression()
    {
        AddStored(101, 8, order: 1);
        _storedLinks.Add(Link(201, 101, 71, "old"));

        var result = await _service.UpdateAsync(SurveyId, 101, Settings((71, "old")));

        result.IsSuccess.Should().BeTrue();
        VerifyNoLinkWrites();
    }

    [Fact]
    public async Task UpdateAsync_DuplicateExistingLinks_KeepsOne()
    {
        AddStored(101, 8, order: 1);
        _storedLinks.AddRange([Link(201, 101, 71, "m"), Link(202, 101, 71, "m")]);

        await _service.UpdateAsync(SurveyId, 101, Settings((71, "m")));

        _links.Verify(r => r.DeleteRangeAsync(
            It.Is<IReadOnlyList<SurveyTemplateRegularExpression>>(l => l.Count == 1 && l[0].Id == 202),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_DoesNotTouchSectionOrderOrRow()
    {
        var stored = AddStored(101, 8, order: 4, layoutRow: 2);
        stored.SectionId = 12;

        await _service.UpdateAsync(SurveyId, 101, new UpdateSurveyQuestionDto { IsMandatory = true, Validations = [] });

        _templates.Verify(r => r.UpdateSettingsAsync(
            It.Is<SurveyTemplate>(t => t.SectionId == 12 && t.QuestionOrder == 4 && t.LayoutRow == 2), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_RemovesValidationsThenTemplate()
    {
        AddStored(101, 8, order: 1);
        _storedLinks.Add(Link(201, 101, 71, "m"));
        List<string> calls = [];
        _links.Setup(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplateRegularExpression>>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("validations")).Returns(Task.CompletedTask);
        _templates.Setup(r => r.DeleteAsync(It.IsAny<SurveyTemplate>(), It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("template")).Returns(Task.CompletedTask);

        var result = await _service.DeleteAsync(SurveyId, 101);

        result.IsSuccess.Should().BeTrue();
        calls.Should().Equal("validations", "template");
    }

    [Fact]
    public async Task DeleteAsync_UsedByRules_IsAConflictNamingThem()
    {
        AddStored(101, 8, order: 1);
        _templates.Setup(r => r.FindRuleNamesUsingQuestionAsync(SurveyId, 8, It.IsAny<CancellationToken>()))
            .ReturnsAsync(["Ektana YN", "Katha Other"]);

        var result = await _service.DeleteAsync(SurveyId, 101);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Ektana YN").And.Contain("Katha Other");
        VerifyNoTemplateDelete();
    }

    [Fact]
    public async Task DeleteAsync_AlreadyDeleted_Succeeds()
    {
        _templates.Setup(r => r.BelongsToSurveyAsync(101, SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.DeleteAsync(SurveyId, 101);

        result.IsSuccess.Should().BeTrue();
        VerifyNoTemplateDelete();
    }

    [Fact]
    public async Task DeleteAsync_OtherSurveyOrUnknown_IsNotFound()
    {
        AddStored(101, 8, order: 1).SurveyId = 6;

        (await _service.DeleteAsync(SurveyId, 101)).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(SurveyId, 999)).IsNotFound.Should().BeTrue();
        VerifyNoTemplateDelete();
    }

    [Fact]
    public async Task SaveLayoutAsync_MissingSurvey_IsNotFound()
    {
        (await _service.SaveLayoutAsync(404, Layout((null, [101])))).IsNotFound.Should().BeTrue();
        VerifyNoLayoutWrite();
    }

    [Fact]
    public async Task SaveLayoutAsync_StaleIds_IsAConflictAndWritesNothing()
    {
        AddStored(101, 8, order: 1);
        AddStored(102, 9, order: 2);

        var result = await _service.SaveLayoutAsync(SurveyId, Layout((null, [102])));

        result.IsConflict.Should().BeTrue("a question was added since the screen loaded");
        VerifyNoLayoutWrite();
    }

    [Fact]
    public async Task SaveLayoutAsync_SectionOfAnotherDepartment_Fails()
    {
        AddStored(101, 8, order: 1);

        var result = await _service.SaveLayoutAsync(SurveyId, Layout((13, [101])));

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
        VerifyNoLayoutWrite();
    }

    [Fact]
    public async Task SaveLayoutAsync_Valid_UpdatesOnlyChangedRowsInOneCall()
    {
        AddStored(101, 8, order: 1);
        AddStored(102, 9, order: 2);
        AddStored(103, 10, order: 3);

        var result = await _service.SaveLayoutAsync(SurveyId, Layout((null, [101]), (12, [103, 102])));

        result.Value.Should().Be(SurveyId);
        _sections.Verify(r => r.GetByDepartmentsAsync(new[] { Department }, It.IsAny<CancellationToken>()), Times.Once);
        _templates.Verify(r => r.UpdateLayoutAsync(
            It.Is<IReadOnlyList<SurveyTemplate>>(changed =>
                changed.Select(t => t.Id).SequenceEqual(new[] { 103, 102 })
                && changed.All(t => t.LayoutRow == 2 && t.SectionId == 12)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveLayoutAsync_Unchanged_WritesNothing()
    {
        AddStored(101, 8, order: 1);

        var result = await _service.SaveLayoutAsync(SurveyId, Layout((null, [101])));

        result.IsSuccess.Should().BeTrue();
        VerifyNoLayoutWrite();
    }

    [Fact]
    public async Task SaveLayoutAsync_ConcurrentlyDeletedRow_IsAConflict()
    {
        AddStored(101, 8, order: 5);
        _templates.Setup(r => r.UpdateLayoutAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var result = await _service.SaveLayoutAsync(SurveyId, Layout((null, [101])));

        result.IsConflict.Should().BeTrue();
    }

    [Fact]
    public async Task SaveLayoutAsync_MoreThan1000ChangedRows_FailsInsteadOfThrowing()
    {
        for (int i = 1; i <= 1001; i++)
        {
            AddStored(i, i, order: i + 1);
        }

        var result = await _service.SaveLayoutAsync(
            SurveyId, Layout([.. Enumerable.Range(1, 1001).Select(i => ((int?)null, new[] { i }))]));

        result.IsFailure.Should().BeTrue("a legacy survey over the batch cap must not answer 500");
        VerifyNoLayoutWrite();
    }

    private static SurveyLayoutDto Layout(params (int? Section, int[] Ids)[] rows)
    {
        return new SurveyLayoutDto
        {
            Rows = [.. rows.Select(r => new SurveyLayoutRowDto { SectionId = r.Section, SurveyTemplateIds = r.Ids })]
        };
    }

    private void VerifyNoLayoutWrite()
    {
        _templates.Verify(r => r.UpdateLayoutAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static UpdateSurveyQuestionDto Settings(params (int ExpressionId, string Message)[] validations)
    {
        return new UpdateSurveyQuestionDto
        {
            IsMandatory = false,
            Validations = [.. validations.Select(v => new SurveyQuestionValidationInputDto
            {
                RegularExpressionId = v.ExpressionId,
                ValidationMessage = v.Message
            })]
        };
    }

    private void VerifyNothingAdded()
    {
        _templates.Verify(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplate>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNoTemplateUpdate()
    {
        _templates.Verify(r => r.UpdateSettingsAsync(It.IsAny<SurveyTemplate>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNoTemplateDelete()
    {
        _templates.Verify(r => r.DeleteAsync(It.IsAny<SurveyTemplate>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNoLinkWrites()
    {
        _links.Verify(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplateRegularExpression>>(), It.IsAny<CancellationToken>()), Times.Never);
        _links.Verify(r => r.UpdateRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplateRegularExpression>>(), It.IsAny<CancellationToken>()), Times.Never);
        _links.Verify(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyTemplateRegularExpression>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private SurveyTemplate AddStored(int id, int questionId, int order, int? layoutRow = null)
    {
        SurveyTemplate template = new()
        {
            SurveyTemplateId = id,
            SurveyId = SurveyId,
            QuestionId = questionId,
            QuestionOrder = order,
            LayoutRow = layoutRow
        };
        _stored.Add(template);
        return template;
    }

    private static SurveyQuestionInfo Question(
        int id, string name, int departmentId = Department, bool isDeleted = false, string typeName = "Drop Down",
        string? languageMetadata = null)
    {
        return new SurveyQuestionInfo
        {
            LanguageMetadata = languageMetadata,
            QuestionId = id,
            Name = name,
            QuestionTypeId = 40,
            QuestionTypeName = typeName,
            DepartmentId = departmentId,
            IsDeleted = isDeleted
        };
    }

    private static QuestionOption Option(int questionId, int responseId, string name, int order, string? languageMetadata = null)
    {
        return new QuestionOption
        {
            QuestionId = questionId,
            ResponseId = responseId,
            Name = name,
            DisplayOrder = order,
            LanguageMetadata = languageMetadata
        };
    }

    private static SurveyTemplateRegularExpression Link(int id, int templateId, int expressionId, string message)
    {
        return new SurveyTemplateRegularExpression
        {
            SurveyTemplateRegularExpressionId = id,
            SurveyTemplateId = templateId,
            RegularExpressionId = expressionId,
            ValidationMessage = message
        };
    }
}
