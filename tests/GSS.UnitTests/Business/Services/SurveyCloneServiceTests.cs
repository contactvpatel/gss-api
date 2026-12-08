using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyCloneServiceTests
{
    private const int SourceId = 5;
    private const int CloneId = 900;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyTemplateRepository> _templates = new();
    private readonly Mock<ISurveyTemplateRegularExpressionRepository> _validations = new();
    private readonly Mock<ISurveyFieldRuleRepository> _rules = new();
    private readonly Mock<ISurveyFieldRuleConditionRepository> _conditions = new();
    private readonly Mock<ISurveyFieldRuleActionRepository> _actions = new();
    private readonly Mock<ISurveyFieldRuleBranchRepository> _branches = new();
    private readonly Mock<ISurveyFieldRuleEffectRepository> _effects = new();
    private readonly Mock<ISurveyScheduleRepository> _schedules = new();
    private readonly Mock<ISurveyOwnerRepository> _owners = new();
    private readonly Mock<ISurveyEntityRepository> _coverage = new();
    private readonly Mock<ISurveyDesignRepository> _designs = new();

    private readonly Survey _source = new()
    {
        SurveyId = SourceId,
        Name = "Source",
        Description = "About",
        SurveySubTypeId = 3,
        DepartmentId = 30,
        SurveyAssignmentTypeId = 2,
        SurveyAnonymousTypeId = 7,
        IsActive = true,
        EnableMultiLanguage = true,
        PrimaryLanguageId = 61,
        LanguageMetadata = "{\"gu\":{\"Name\":\"n\",\"Description\":\"d\"}}",
        AllowDeletedQuestionResponseInDataDump = true,
        ShowSectionsAsSteps = true,
        ShowQuestionsSideBySide = true
    };

    private readonly List<SurveyTemplate> _storedTemplates = [];
    private readonly List<SurveyTemplateRegularExpression> _storedValidations = [];
    private readonly List<SurveyFieldRule> _storedRules = [];
    private readonly List<SurveyFieldRuleCondition> _storedConditions = [];
    private readonly List<SurveyFieldRuleAction> _storedActions = [];
    private readonly List<SurveyFieldRuleBranch> _storedBranches = [];
    private readonly List<SurveyFieldRuleEffect> _storedEffects = [];
    private readonly List<SurveySchedule> _storedSchedules = [];
    private readonly List<SurveyOwner> _storedOwners = [];
    private readonly List<SurveyEntity> _storedCoverage = [];

    private readonly List<string> _calls = [];
    private Survey? _added;
    private readonly List<List<SurveyTemplate>> _addedTemplates = [];
    private readonly List<SurveyTemplateRegularExpression> _addedValidations = [];
    private readonly List<SurveyFieldRule> _addedRules = [];
    private readonly List<SurveyFieldRuleCondition> _addedConditions = [];
    private readonly List<SurveyFieldRuleAction> _addedActions = [];
    private readonly List<SurveyFieldRuleBranch> _addedBranches = [];
    private readonly List<SurveyFieldRuleEffect> _addedEffects = [];
    private readonly List<SurveySchedule> _addedSchedules = [];
    private readonly List<SurveyOwner> _addedOwners = [];
    private readonly List<SurveyEntity> _addedCoverage = [];
    private SurveyDesign? _storedDesign;
    private SurveyDesign? _addedDesign;
    private int _nextId = 1000;
    private readonly SurveyCloneService _service;

    public SurveyCloneServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SourceId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("lock"))
            .ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SourceId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("read"))
            .ReturnsAsync(_source);
        _surveys.Setup(r => r.AddAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Survey survey, CancellationToken _) =>
            {
                survey.Id = CloneId;
                _added = survey;
                return survey;
            });
        _surveys.Setup(r => r.GetDetailAsync(CloneId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = CloneId, Name = "Copy", SurveySubTypeName = "Sub" });

        _templates.Setup(r => r.GetBySurveyAsync(SourceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedTemplates);
        _validations.Setup(r => r.GetByTemplatesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedValidations);
        _rules.Setup(r => r.GetBySurveyAsync(SourceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedRules);
        _conditions.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedConditions);
        _actions.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedActions);
        _branches.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedBranches);
        _effects.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedEffects);
        _schedules.Setup(r => r.GetBySurveyAsync(SourceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedSchedules);
        _owners.Setup(r => r.GetBySurveyAsync(SourceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedOwners);
        _coverage.Setup(r => r.GetBySurveyAsync(SourceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedCoverage);

        CaptureAdds<ISurveyTemplateRepository, SurveyTemplate>(_templates, rows => _addedTemplates.Add([.. rows]));
        CaptureAdds<ISurveyTemplateRegularExpressionRepository, SurveyTemplateRegularExpression>(_validations, _addedValidations.AddRange);
        CaptureAdds<ISurveyFieldRuleRepository, SurveyFieldRule>(_rules, _addedRules.AddRange);
        CaptureAdds<ISurveyFieldRuleConditionRepository, SurveyFieldRuleCondition>(_conditions, _addedConditions.AddRange);
        CaptureAdds<ISurveyFieldRuleActionRepository, SurveyFieldRuleAction>(_actions, _addedActions.AddRange);
        CaptureAdds<ISurveyFieldRuleBranchRepository, SurveyFieldRuleBranch>(_branches, _addedBranches.AddRange);
        CaptureAdds<ISurveyFieldRuleEffectRepository, SurveyFieldRuleEffect>(_effects, _addedEffects.AddRange);
        CaptureAdds<ISurveyScheduleRepository, SurveySchedule>(_schedules, _addedSchedules.AddRange);
        CaptureAdds<ISurveyOwnerRepository, SurveyOwner>(_owners, _addedOwners.AddRange);
        CaptureAdds<ISurveyEntityRepository, SurveyEntity>(_coverage, _addedCoverage.AddRange);
        _designs.Setup(r => r.GetBySurveyAsync(SourceId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedDesign);
        _designs.Setup(r => r.AddAsync(It.IsAny<SurveyDesign>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyDesign design, CancellationToken _) =>
            {
                _addedDesign = design;
                return design;
            });

        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyCloneService(
            _surveys.Object, _templates.Object, _validations.Object, _rules.Object, _conditions.Object, _actions.Object,
            _branches.Object, _effects.Object, _schedules.Object, _owners.Object, _coverage.Object, _designs.Object, unitOfWork.Object,
            NullLogger<SurveyCloneService>.Instance);
    }

    [Fact]
    public async Task CloneAsync_CopiesEverySurveyColumn_AsInactiveDraft()
    {
        await CloneAsync();

        _added.Should().BeEquivalentTo(
            _source,
            o => o.Excluding(s => s.Id).Excluding(s => s.SurveyId).Excluding(s => s.Name).Excluding(s => s.IsActive));
        _added!.Name.Should().Be("Copy");
        _added.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task CloneAsync_CopiesQuestionsWithLayout_AndRemapsValidations()
    {
        _storedTemplates.AddRange([Template(11, question: 100, layoutRow: 1), Template(12, question: 101, layoutRow: null)]);
        _storedValidations.AddRange([Validation(21, template: 12, expression: 8), Validation(22, template: 11, expression: 9)]);

        await CloneAsync();

        var templates = _addedTemplates.Should().ContainSingle().Subject;
        templates.Should().BeEquivalentTo(
            [Template(0, question: 100, layoutRow: 1), Template(0, question: 101, layoutRow: null)],
            o => o.Excluding(t => t.Id).Excluding(t => t.SurveyTemplateId).Excluding(t => t.SurveyId));
        templates.Should().OnlyContain(t => t.SurveyId == CloneId);
        int first = templates.Single(t => t.QuestionId == 100).Id;
        int second = templates.Single(t => t.QuestionId == 101).Id;
        _addedValidations.Select(v => (v.SurveyTemplateId, v.RegularExpressionId, v.ValidationMessage))
            .Should().Equal((second, 8, "message 8"), (first, 9, "message 9"));
    }

    [Fact]
    public async Task CloneAsync_CopiesRules_OnNewRuleIds()
    {
        _storedRules.Add(new SurveyFieldRule { SurveyFieldRuleId = 31, SurveyId = SourceId, Name = "Show", LogicalOperatorId = 4 });
        _storedRules.Add(new SurveyFieldRule { SurveyFieldRuleId = 32, SurveyId = SourceId, Name = "Off", LogicalOperatorId = 4, IsActive = false });
        _storedConditions.Add(new SurveyFieldRuleCondition
        {
            SurveyFieldRuleConditionId = 41,
            SurveyFieldRuleId = 31,
            QuestionId = 100,
            ComparisonOperatorId = 5,
            ResponseId = 6,
            ResponseValue = "yes"
        });
        _storedActions.Add(new SurveyFieldRuleAction { SurveyFieldRuleActionId = 51, SurveyFieldRuleId = 31, ActionId = 7, QuestionId = 101 });
        _storedBranches.Add(new SurveyFieldRuleBranch { SurveyFieldRuleBranchId = 61, SurveyFieldRuleId = 32, BranchType = "GoToSection", SectionId = 9 });
        _storedBranches.Add(new SurveyFieldRuleBranch
        {
            SurveyFieldRuleBranchId = 62,
            SurveyFieldRuleId = 31,
            BranchType = "EndSurvey",
            EndingJson = """{"heading":"Done"}"""
        });
        _storedEffects.Add(new SurveyFieldRuleEffect { SurveyFieldRuleEffectId = 71, SurveyFieldRuleId = 31, EffectType = "SetValue", QuestionId = 101, ResponseId = 8 });
        _storedEffects.Add(new SurveyFieldRuleEffect { SurveyFieldRuleEffectId = 72, SurveyFieldRuleId = 32, EffectType = "SetValue", QuestionId = 102, Value = "42" });

        await CloneAsync();

        _addedRules.Select(r => (r.SurveyId, r.Name, r.LogicalOperatorId, r.IsActive))
            .Should().Equal((CloneId, "Show", 4, true), (CloneId, "Off", 4, false));
        var rule = _addedRules[0];
        rule.Id.Should().NotBe(31);
        var condition = _addedConditions.Should().ContainSingle().Subject;
        (condition.SurveyFieldRuleId, condition.QuestionId, condition.ComparisonOperatorId, condition.ResponseId, condition.ResponseValue)
            .Should().Be((rule.Id, 100, 5, 6, "yes"));
        var action = _addedActions.Should().ContainSingle().Subject;
        (action.SurveyFieldRuleId, action.ActionId, action.QuestionId).Should().Be((rule.Id, 7, 101));
        _addedBranches.Select(b => (b.SurveyFieldRuleId, b.BranchType, b.SectionId, b.EndingJson)).Should().Equal(
            (_addedRules[1].Id, "GoToSection", 9, null),
            (rule.Id, "EndSurvey", null, """{"heading":"Done"}"""));
        _addedEffects.Select(e => (e.SurveyFieldRuleId, e.EffectType, e.QuestionId, e.ResponseId, e.Value)).Should().Equal(
            (rule.Id, "SetValue", 101, (int?)8, (string?)null),
            (_addedRules[1].Id, "SetValue", 102, null, "42"));
    }

    [Fact]
    public async Task CloneAsync_CopiesFirstScheduleOwnersAndCoverage()
    {
        _storedSchedules.AddRange([Schedule(61, geoLevel: 3), Schedule(62, geoLevel: 8)]);
        _storedOwners.Add(new SurveyOwner { SurveyOwnerId = 71, SurveyId = SourceId, SurveyOwnerTypeId = 49, RoleId = 500 });
        _storedCoverage.Add(new SurveyEntity { SurveyEntityId = 81, SurveyId = SourceId, GeoLevelId = 3, EntityTypeId = 40, EntityId = null });

        await CloneAsync();

        var schedule = _addedSchedules.Should().ContainSingle().Subject;
        schedule.Should().BeEquivalentTo(
            Schedule(0, geoLevel: 3),
            o => o.Excluding(s => s.Id).Excluding(s => s.SurveyScheduleId).Excluding(s => s.SurveyId));
        schedule.SurveyId.Should().Be(CloneId);
        _addedOwners.Select(o => (o.SurveyId, o.SurveyOwnerTypeId, o.RoleId)).Should().Equal((CloneId, 49, 500));
        _addedCoverage.Select(e => (e.SurveyId, e.GeoLevelId, e.EntityTypeId, e.EntityId))
            .Should().Equal((CloneId, 3, (int?)40, (int?)null));
    }

    [Fact]
    public async Task CloneAsync_SourceEntitiesAreNotModified()
    {
        _storedTemplates.Add(Template(11, question: 100, layoutRow: 1));
        _storedValidations.Add(Validation(21, template: 11, expression: 8));
        _storedRules.Add(new SurveyFieldRule { SurveyFieldRuleId = 31, SurveyId = SourceId, Name = "Show" });

        await CloneAsync();

        (_source.SurveyId, _source.Name, _source.IsActive).Should().Be((SourceId, "Source", true));
        (_storedTemplates[0].Id, _storedTemplates[0].SurveyId).Should().Be((11, SourceId));
        (_storedValidations[0].Id, _storedValidations[0].SurveyTemplateId).Should().Be((21, 11));
        (_storedRules[0].Id, _storedRules[0].SurveyId).Should().Be((31, SourceId));
    }

    [Fact]
    public async Task CloneAsync_BareSurvey_AddsOnlyTheSurvey()
    {
        await CloneAsync();

        _added.Should().NotBeNull();
        _validations.VerifyNoOtherCalls();
        _conditions.VerifyNoOtherCalls();
        _actions.VerifyNoOtherCalls();
        _branches.VerifyNoOtherCalls();
        _effects.VerifyNoOtherCalls();
        _addedTemplates.Should().BeEmpty();
        _addedRules.Should().BeEmpty();
        _addedSchedules.Should().BeEmpty();
        _addedOwners.Should().BeEmpty();
        _addedCoverage.Should().BeEmpty();
        _addedDesign.Should().BeNull();
    }

    [Fact]
    public async Task CloneAsync_CopiesTheDesign()
    {
        _storedDesign = new SurveyDesign
        {
            SurveyDesignId = 91,
            SurveyId = SourceId,
            SurveyThemeId = 4,
            OverridesJson = "{\"color.primary\":\"#A33A3A\"}",
            ThankYouJson = "{\"heading\":\"Thanks\"}"
        };

        await CloneAsync();

        _addedDesign.Should().NotBeNull();
        (_addedDesign!.SurveyId, _addedDesign.SurveyThemeId, _addedDesign.OverridesJson, _addedDesign.ThankYouJson)
            .Should().Be((CloneId, 4, _storedDesign.OverridesJson, _storedDesign.ThankYouJson));
        _storedDesign.SurveyId.Should().Be(SourceId);
    }

    [Fact]
    public async Task CloneAsync_MoreThanOneBatch_WritesInChunks()
    {
        _storedTemplates.AddRange(Enumerable.Range(1, 1001).Select(i => Template(i, question: i, layoutRow: null)));
        _storedValidations.Add(Validation(21, template: 1001, expression: 8));

        await CloneAsync();

        _addedTemplates.Select(chunk => chunk.Count).Should().Equal(1000, 1);
        _addedValidations.Single().SurveyTemplateId.Should().Be(_addedTemplates[1][0].Id);
    }

    [Fact]
    public async Task CloneAsync_LocksBeforeReading()
    {
        await CloneAsync();

        _calls.Should().StartWith(["lock", "read"]);
    }

    [Fact]
    public async Task CloneAsync_MissingSurvey_IsNotFound()
    {
        var result = await _service.CloneAsync(404, new CloneSurveyDto { Name = "Copy" });

        result.IsNotFound.Should().BeTrue();
        _surveys.Verify(r => r.AddAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CloneAsync_ReturnsTheNewSurvey()
    {
        var result = await CloneAsync();

        (result.SurveyId, result.Name, result.SurveySubTypeName).Should().Be((CloneId, "Copy", "Sub"));
    }

    private async Task<SurveyDto> CloneAsync()
    {
        var result = await _service.CloneAsync(SourceId, new CloneSurveyDto { Name = "Copy" });
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    private void CaptureAdds<TRepository, TEntity>(Mock<TRepository> repository, Action<IReadOnlyList<TEntity>> capture)
        where TRepository : class, IRepository<TEntity>
        where TEntity : EntityBase
    {
        repository
            .Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<TEntity>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<TEntity> rows, CancellationToken _) =>
            {
                rows.Should().NotBeEmpty().And.OnlyContain(row => row.Id == 0);
                foreach (var row in rows)
                {
                    row.Id = _nextId++;
                }

                capture(rows);
            });
    }

    private static SurveyTemplate Template(int id, int question, int? layoutRow)
    {
        return new SurveyTemplate
        {
            SurveyTemplateId = id,
            SurveyId = SourceId,
            QuestionId = question,
            IsMandatory = true,
            IsConditional = true,
            QuestionOrder = question,
            Remarks = "note",
            SectionId = 9,
            LayoutRow = layoutRow
        };
    }

    private static SurveyTemplateRegularExpression Validation(int id, int template, int expression)
    {
        return new SurveyTemplateRegularExpression
        {
            SurveyTemplateRegularExpressionId = id,
            SurveyTemplateId = template,
            RegularExpressionId = expression,
            ValidationMessage = $"message {expression}"
        };
    }

    private static SurveySchedule Schedule(int id, int geoLevel)
    {
        return new SurveySchedule
        {
            SurveyScheduleId = id,
            SurveyId = SourceId,
            GeoLevelId = geoLevel,
            StartDate = new DateTime(2026, 1, 1),
            EndDate = new DateTime(2026, 12, 31),
            SurveyFrequencyTypeId = 51,
            AllowOnDemandSurveyCreation = true
        };
    }
}
