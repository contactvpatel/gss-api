using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyResultsServiceTests
{
    private const int SurveyId = 5;

    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyQuestionService> _questions = new();
    private readonly Mock<ISectionRepository> _sections = new();
    private readonly Mock<ISurveyResultsRepository> _results = new();
    private readonly SurveyResultsService _service;

    private readonly IReadOnlyList<SurveyQuestionDto> _surveyQuestions =
    [
        new() { SurveyTemplateId = 1, QuestionId = 10, QuestionTypeName = "Text Box", SectionId = 7 },
        new() { SurveyTemplateId = 2, QuestionId = 11, QuestionTypeName = "Multiple CheckBox", SectionId = 4 },
        new() { SurveyTemplateId = 3, QuestionId = 12, QuestionTypeName = "Drop Down" }
    ];

    public SurveyResultsServiceTests()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDto>.Success(new SurveyDto { SurveyId = SurveyId }));
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success(_surveyQuestions));
        _sections.Setup(r => r.FindByIdsAsync(It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 4, 7 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Section { SectionId = 7, Name = "Daily" }, new Section { SectionId = 4, Name = "Weekly" }]);
        _results.Setup(r => r.GetAsync(It.IsAny<SurveyResultsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResultsAggregate { ResponseCount = 3 });
        _service = new SurveyResultsService(_surveys.Object, _questions.Object, _sections.Object, _results.Object);
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());

        var result = await _service.GetSummaryAsync(SurveyId);

        result.IsNotFound.Should().BeTrue();
        _results.Verify(r => r.GetAsync(It.IsAny<SurveyResultsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task QuestionsGone_IsNotFound()
    {
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.NotFound());

        var result = await _service.GetSummaryAsync(SurveyId);

        result.IsNotFound.Should().BeTrue();
        _results.Verify(r => r.GetAsync(It.IsAny<SurveyResultsQuery>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PassesTheQuestionKindsToTheRepository()
    {
        SurveyResultsQuery? sent = null;
        _results.Setup(r => r.GetAsync(It.IsAny<SurveyResultsQuery>(), It.IsAny<CancellationToken>()))
            .Callback<SurveyResultsQuery, CancellationToken>((q, _) => sent = q)
            .ReturnsAsync(new SurveyResultsAggregate());

        await _service.GetSummaryAsync(SurveyId);

        sent.Should().BeEquivalentTo(SurveyResultKinds.Query(SurveyId, _surveyQuestions));
    }

    [Fact]
    public async Task NamesSections()
    {
        var result = await _service.GetSummaryAsync(SurveyId);

        result.IsSuccess.Should().BeTrue();
        result.Value.ResponseCount.Should().Be(3);
        result.Value.Questions.Select(q => q.SectionName).Should().Equal("Daily", "Weekly", null);
    }

    [Fact]
    public async Task WithoutSections_ReadsNone()
    {
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success([new SurveyQuestionDto { QuestionId = 1, QuestionTypeName = "Consent" }]));

        var result = await _service.GetSummaryAsync(SurveyId);

        result.Value.Questions.Should().ContainSingle();
        _sections.Verify(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
