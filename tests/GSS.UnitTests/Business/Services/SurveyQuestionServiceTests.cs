using FluentAssertions;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.UnitTests.Common;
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

        _service = new SurveyQuestionService(_surveys.Object, _templates.Object, _links.Object, _expressions.Object);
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
        _activeExpressions.Add(new RegularExpression { RegularExpressionId = 71, Name = "digits" });

        var question = (await _service.GetAsync(SurveyId)).Value.Single();

        question.Name.Should().Be("Ektana");
        question.QuestionTypeName.Should().Be("Drop Down");
        question.IsMandatory.Should().BeTrue();
        question.Remarks.Should().Be("note");
        question.SectionId.Should().Be(12);
        question.Responses.Should().ContainSingle().Which.Name.Should().Be("Yes");
        question.Validations.Select(v => (v.SurveyTemplateRegularExpressionId, v.RegularExpressionId, v.Name, v.ValidationMessage))
            .Should().Equal((201, 71, "digits", "Digits only"), (202, 72, "", "Gone"));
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

    private static SurveyQuestionInfo Question(int id, string name, int departmentId = Department, bool isDeleted = false)
    {
        return new SurveyQuestionInfo
        {
            QuestionId = id,
            Name = name,
            QuestionTypeId = 40,
            QuestionTypeName = "Drop Down",
            DepartmentId = departmentId,
            IsDeleted = isDeleted
        };
    }

    private static QuestionOption Option(int questionId, int responseId, string name, int order)
    {
        return new QuestionOption { QuestionId = questionId, ResponseId = responseId, Name = name, DisplayOrder = order };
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
