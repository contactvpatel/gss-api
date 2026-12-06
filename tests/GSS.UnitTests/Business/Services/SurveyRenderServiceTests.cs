using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.UnitTests.Common;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyRenderServiceTests
{
    private const int SurveyId = 5;

    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyQuestionService> _questions = new();
    private readonly Mock<ISurveyFieldRuleService> _rules = new();
    private readonly Mock<ISurveyDesignService> _designs = new();
    private readonly Mock<ISurveyLanguageService> _languages = new();
    private readonly Mock<ISectionRepository> _sections = new();
    private readonly SurveyRenderService _service;

    public SurveyRenderServiceTests()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<SurveyDto>.Success(new SurveyDto
            {
                SurveyId = SurveyId,
                Name = "Sabha report",
                Description = "Weekly",
                ShowSectionsAsSteps = true,
                ShowQuestionsSideBySide = true
            }));
        _surveys.Setup(s => s.GetLookupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyLookupsDto
        {
            Actions = [new SurveyCodeDto { CodeId = 1, Name = "Show" }],
            LogicalOperators = [new SurveyCodeDto { CodeId = 2, Name = "All" }],
            ComparisonOperators = [new SurveyCodeDto { CodeId = 3, Name = "Equals" }],
            Languages = [new SurveyCodeDto { CodeId = 9, Name = "Gujarati" }]
        });
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IReadOnlyList<SurveyQuestionDto>>.Success(
            [
                new SurveyQuestionDto { SurveyTemplateId = 1, SectionId = 7 },
                new SurveyQuestionDto { SurveyTemplateId = 2, SectionId = 4 },
                new SurveyQuestionDto { SurveyTemplateId = 3, SectionId = 7 },
                new SurveyQuestionDto { SurveyTemplateId = 4 }
            ]));
        _rules.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<IReadOnlyList<SurveyFieldRuleDto>>.Success(
            [
                new SurveyFieldRuleDto { SurveyFieldRuleId = 1, IsActive = true },
                new SurveyFieldRuleDto { SurveyFieldRuleId = 2, IsActive = false }
            ]));
        _designs.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDesignDto>.Success(new SurveyDesignDto { IsSaved = true }));
        _sections.Setup(r => r.FindByIdsAsync(new[] { 4, 7 }, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new Section
            {
                SectionId = 7,
                Name = "Attendance",
                Description = "Who came",
                LanguageMetadata = "{\"gu\":{\"Name\":\"હાજરી\",\"Description\":\"\"}}"
            },
            new Section { SectionId = 4, Name = "Venue" }
        ]);

        _languages.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLanguagesDto>.Success(new SurveyLanguagesDto()));

        _service = new SurveyRenderService(
            _surveys.Object, _questions.Object, _rules.Object, _designs.Object, _languages.Object, _sections.Object);
    }

    [Fact]
    public async Task GetAsync_GivesTheLanguages_OpeningInTheGujaratiPrimary()
    {
        _languages.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<SurveyLanguagesDto>.Success(new SurveyLanguagesDto
            {
                EnableMultiLanguage = true,
                PrimaryLanguageId = 9,
                PrimaryLanguage = "gu",
                Translations = new Dictionary<string, SurveyTranslationDto>
                {
                    ["gu"] = new() { Name = "સભા રિપોર્ટ", Description = "સાપ્તાહિક" }
                }
            }));

        var languages = (await _service.GetAsync(SurveyId)).Value.Languages;

        (languages.EnableMultiLanguage, languages.PrimaryLanguage).Should().Be((true, "gu"));
        languages.Translations["gu"].Name.Should().Be("સભા રિપોર્ટ");
    }

    [Fact]
    public async Task GetAsync_SingleLanguage_OpensInEnglish()
    {
        var languages = (await _service.GetAsync(SurveyId)).Value.Languages;

        (languages.EnableMultiLanguage, languages.PrimaryLanguage).Should().Be((false, "en"));
        languages.Translations.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_PutsTogetherEverythingTheRendererNeeds()
    {
        var render = (await _service.GetAsync(SurveyId)).Value;

        (render.SurveyId, render.Name, render.Description, render.ShowSectionsAsSteps, render.ShowQuestionsSideBySide)
            .Should().Be((SurveyId, "Sabha report", "Weekly", true, true));
        render.Questions.Select(q => q.SurveyTemplateId).Should().Equal(1, 2, 3, 4);
        render.Sections.Select(s => (s.SectionId, s.Name, s.Description))
            .Should().Equal((4, "Venue", (string?)null), (7, "Attendance", "Who came"));
        render.Sections[1].Translations!["gu"].Should().Be(new SectionTranslationDto { Name = "હાજરી" });
        render.Sections[0].Translations.Should().BeNull();
        render.FieldRules.Select(r => r.SurveyFieldRuleId).Should().Equal(1);
        render.RuleLookups.Actions.Single().Name.Should().Be("Show");
        render.RuleLookups.ComparisonOperators.Single().Name.Should().Be("Equals");
        render.Design.IsSaved.Should().BeTrue();
    }

    [Fact]
    public async Task GetAsync_WithoutSections_ReadsNone()
    {
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success([new SurveyQuestionDto { SurveyTemplateId = 1 }]));

        (await _service.GetAsync(SurveyId)).Value.Sections.Should().BeEmpty();
        _sections.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAsync_MissingSurvey_IsNotFound()
    {
        _surveys.Setup(s => s.GetDetailAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());

        (await _service.GetAsync(9)).IsNotFound.Should().BeTrue();
        _questions.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAsync_SurveyDeletedBetweenTheReads_IsNotFound()
    {
        _designs.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDesignDto>.NotFound());

        (await _service.GetAsync(SurveyId)).IsNotFound.Should().BeTrue();
    }
}
