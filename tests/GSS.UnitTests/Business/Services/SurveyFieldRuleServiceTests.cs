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
public class SurveyFieldRuleServiceTests
{
    private const int SurveyId = 5;
    private const int Source = 8;
    private const int Target = 9;
    private const int NotOnSurvey = 99;
    private const int SourceSection = 100;
    private const int TargetSection = 200;

    private const int MatchAny = 32;
    private const int MatchAll = 33;
    private const int Equal = 34;
    private const int Show = 30;
    private const int Hide = 31;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyTemplateRepository> _templates = new();
    private readonly Mock<IResponseRepository> _responses = new();
    private readonly Mock<ISurveyFieldRuleRepository> _rules = new();
    private readonly Mock<ISurveyFieldRuleConditionRepository> _conditions = new();
    private readonly Mock<ISurveyFieldRuleActionRepository> _actions = new();
    private readonly Mock<ISurveyFieldRuleBranchRepository> _branches = new();
    private readonly Mock<ISurveyFieldRuleEffectRepository> _effects = new();
    private readonly Mock<ISectionRepository> _sections = new();
    private readonly SurveyFieldRuleService _service;

    private readonly List<SurveyFieldRule> _storedRules = [];
    private readonly List<SurveyFieldRuleCondition> _storedConditions = [];
    private readonly List<SurveyFieldRuleAction> _storedActions = [];
    private readonly List<SurveyFieldRuleBranch> _storedBranches = [];
    private readonly List<SurveyFieldRuleEffect> _storedEffects = [];

    /// <summary>Every repository write, in order.</summary>
    private readonly List<string> _writes = [];

    public SurveyFieldRuleServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId });
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            Code("LogicalOperatorId", MatchAny, "Match Any"),
            Code("LogicalOperatorId", MatchAll, "Match All"),
            Code("ComparisonOperatorId", Equal, "Equal"),
            Code("ActionId", Show, "Show"),
            Code("ActionId", Hide, "Hide")
        ]);
        _templates.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyTemplate { SurveyTemplateId = 1, SurveyId = SurveyId, QuestionId = Source, QuestionOrder = 1, SectionId = SourceSection },
            new SurveyTemplate { SurveyTemplateId = 2, SurveyId = SurveyId, QuestionId = Target, QuestionOrder = 2, SectionId = TargetSection }
        ]);
        _sections.Setup(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) =>
                ids.Where(id => id == TargetSection).Select(id => new Section { SectionId = id, Name = "Follow-up" }).ToList());
        _templates.Setup(r => r.GetQuestionInfosAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => ids.Select(id => new SurveyQuestionInfo
            {
                QuestionId = id,
                Name = $"question {id}",
                QuestionTypeName = "Drop Down"
            }).ToList());
        _templates.Setup(r => r.GetQuestionOptionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new QuestionOption { QuestionId = Source, ResponseId = 1, Name = "Yes" }]);
        _responses.Setup(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Response { ResponseId = 1, Name = "Yes" }]);

        _rules.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _storedRules]);
        _rules.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, CancellationToken _) => _storedRules.SingleOrDefault(r => r.Id == id));
        _conditions.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _storedConditions.Where(c => ids.Contains(c.SurveyFieldRuleId)).ToList());
        _actions.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _storedActions.Where(a => ids.Contains(a.SurveyFieldRuleId)).ToList());
        _branches.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _storedBranches.Where(b => ids.Contains(b.SurveyFieldRuleId)).ToList());
        _branches.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleBranch>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("add branches")).Returns(Task.CompletedTask);
        _branches.Setup(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleBranch>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("delete branches")).Returns(Task.CompletedTask);
        _effects.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _storedEffects.Where(e => ids.Contains(e.SurveyFieldRuleId)).ToList());
        _effects.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleEffect>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("add effects")).Returns(Task.CompletedTask);
        _effects.Setup(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleEffect>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("delete effects")).Returns(Task.CompletedTask);

        _rules.Setup(r => r.AddAsync(It.IsAny<SurveyFieldRule>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyFieldRule rule, CancellationToken _) =>
            {
                _writes.Add("add rule");
                rule.SurveyFieldRuleId = 70;
                return rule;
            });
        _rules.Setup(r => r.UpdateAsync(It.IsAny<SurveyFieldRule>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("update rule")).ReturnsAsync(true);
        _rules.Setup(r => r.DeleteAsync(It.IsAny<SurveyFieldRule>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("delete rule")).Returns(Task.CompletedTask);
        _rules.Setup(r => r.UpdateActiveAsync(It.IsAny<SurveyFieldRule>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyFieldRule rule, CancellationToken _) => _writes.Add(rule.IsActive ? "enable rule" : "disable rule"))
            .ReturnsAsync(true);
        _conditions.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleCondition>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("add conditions")).Returns(Task.CompletedTask);
        _conditions.Setup(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleCondition>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("delete conditions")).Returns(Task.CompletedTask);
        _actions.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleAction>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("add actions")).Returns(Task.CompletedTask);
        _actions.Setup(r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveyFieldRuleAction>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _writes.Add("delete actions")).Returns(Task.CompletedTask);

        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyFieldRuleService(
            _surveys.Object, _templates.Object, _responses.Object, _rules.Object, _conditions.Object, _actions.Object,
            _branches.Object, _effects.Object, _sections.Object, unitOfWork.Object, NullLogger<SurveyFieldRuleService>.Instance);
    }

    [Fact]
    public async Task CreateAsync_BranchesOnly_WritesThem_AndReturnsSectionNamesAndEnding()
    {
        SurveyRuleEndingDto ending = new()
        {
            Heading = "Not eligible",
            Message = "Thanks anyway.",
            Translations = new Dictionary<string, SurveyThankYouTranslationDto> { ["gu"] = new() { Heading = "આભાર", Message = "" } }
        };

        var result = await _service.CreateAsync(SurveyId, Request(actions: []) with
        {
            Branches =
            [
                Branch("ShowSection", TargetSection),
                Branch("EndSurvey", ending: ending)
            ]
        });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("add rule", "add conditions", "add branches");
        _branches.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyFieldRuleBranch>>(b => b.Count == 2 && b.All(x => x.SurveyFieldRuleId == 70)
                && b[0].BranchType == "ShowSection" && b[0].SectionId == TargetSection && b[0].EndingJson == null
                && b[1].BranchType == "EndSurvey" && b[1].SectionId == null && b[1].EndingJson!.Contains("આભાર")),
            It.IsAny<CancellationToken>()), Times.Once);
        result.Value.Actions.Should().BeEmpty();
        result.Value.Branches.Should().HaveCount(2);
        result.Value.Branches[0].SectionName.Should().Be("Follow-up");
        result.Value.Branches[1].SectionName.Should().BeNull();
        result.Value.Branches[1].Ending.Should().BeEquivalentTo(ending);
    }

    [Theory]
    [InlineData("GoToSection", SourceSection, "Section 100 does not come after the rule's questions, so the rule cannot go to it.")]
    [InlineData("HideSection", SourceSection, "Section 100 holds a question of the rule's conditions, so the rule cannot show or hide it.")]
    [InlineData("ShowSection", 300, "Section 300 is not on the survey.")]
    public async Task CreateAsync_BrokenBranch_FailsWithoutWriting(string type, int sectionId, string message)
    {
        var result = await _service.CreateAsync(SurveyId, Request() with { Branches = [Branch(type, sectionId)] });

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be(message);
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_GoToALaterSection_IsAccepted()
    {
        var result = await _service.CreateAsync(SurveyId, Request() with { Branches = [Branch("GoToSection", TargetSection)] });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("add rule", "add conditions", "add actions", "add branches");
    }

    [Fact]
    public async Task UpdateAsync_WithoutBranches_KeepsTheStoredOnes()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredBranch(4, "GoToSection", TargetSection);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: []) with { Name = "renamed" });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("update rule");
    }

    [Fact]
    public async Task UpdateAsync_NoActionLeft_Fails()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredBranch(4, "EndSurvey", null);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: []) with { Branches = [] });

        // The validator answers this request first; the service also holds when the stored branches are the last action.
        result.IsSuccess.Should().BeFalse();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_EmptyBranches_RemovesTheStoredOnes()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);
        AddStoredBranch(4, "EndSurvey", null);

        var result = await _service.UpdateAsync(SurveyId, 70, Request() with { Branches = [] });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("delete branches", "update rule");
    }

    [Fact]
    public async Task UpdateAsync_ConditionMovedAfterTheGoToSection_Fails()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);
        AddStoredBranch(4, "GoToSection", TargetSection);
        _templates.Setup(r => r.GetQuestionOptionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new QuestionOption { QuestionId = Source, ResponseId = 1, Name = "Yes" }, new QuestionOption { QuestionId = Target, ResponseId = 2, Name = "No" }]);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: []) with
        {
            Conditions = [Condition(Target, Equal, responseId: 2)]
        });

        result.ErrorMessage.Should().Be("Section 200 does not come after the rule's questions, so the rule cannot go to it.");
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_EffectsOnly_WritesThem_AndReturnsNames()
    {
        _templates.Setup(r => r.GetQuestionOptionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new QuestionOption { QuestionId = Source, ResponseId = 1, Name = "Yes" }, new QuestionOption { QuestionId = Target, ResponseId = 2, Name = "No" }]);
        _responses.Setup(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Response { ResponseId = 1, Name = "Yes" }, new Response { ResponseId = 2, Name = "No" }]);

        var result = await _service.CreateAsync(SurveyId, Request(actions: []) with
        {
            Effects = [Effect("Require", Target), Effect("SetValue", Target, responseId: 2)]
        });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("add rule", "add conditions", "add effects");
        _effects.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyFieldRuleEffect>>(e => e.Count == 2 && e.All(x => x.SurveyFieldRuleId == 70 && x.QuestionId == Target)
                && e[0].EffectType == "Require" && e[0].ResponseId == null && e[1].EffectType == "SetValue" && e[1].ResponseId == 2),
            It.IsAny<CancellationToken>()), Times.Once);
        result.Value!.Effects.Should().HaveCount(2);
        result.Value.Effects[0].QuestionName.Should().Be("question 9");
        result.Value.Effects[0].ResponseName.Should().BeNull();
        result.Value.Effects[1].ResponseName.Should().Be("No");
    }

    [Fact]
    public async Task CreateAsync_SetValueOffTheQuestionsResponses_FailsWithoutWriting()
    {
        var result = await _service.CreateAsync(SurveyId, Request() with { Effects = [Effect("SetValue", Target, responseId: 1)] });

        result.ErrorMessage.Should().Be("Question 9 needs one of its responses.");
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_WithoutEffects_KeepsTheStoredOnes()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredEffect(5, "Disable", Target);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: []) with { Name = "renamed" });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("update rule");
    }

    [Fact]
    public async Task UpdateAsync_EmptyEffects_RemovesTheStoredOnes()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);
        AddStoredEffect(5, "Require", Target);

        var result = await _service.UpdateAsync(SurveyId, 70, Request() with { Effects = [] });

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        _writes.Should().Equal("delete effects", "update rule");
    }

    [Fact]
    public async Task UpdateAsync_RemovingTheLastEffect_Fails()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredEffect(5, "Require", Target);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: []) with { Effects = [] });

        result.ErrorMessage.Should().Be("At least one action is required.");
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAsync_RemovesEffectsToo()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredEffect(5, "Enable", Target);

        (await _service.DeleteAsync(SurveyId, 70)).IsSuccess.Should().BeTrue();

        _writes.Should().Equal("delete conditions", "delete effects", "delete rule");
    }

    [Fact]
    public async Task DeleteAsync_RemovesBranchesToo()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredBranch(4, "EndSurvey", null);

        (await _service.DeleteAsync(SurveyId, 70)).IsSuccess.Should().BeTrue();

        _writes.Should().Equal("delete conditions", "delete branches", "delete rule");
    }

    [Fact]
    public async Task Writes_OnAMissingSurvey_AreNotFound_AndWriteNothing()
    {
        (await _service.CreateAsync(404, Request())).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(404, 70, Request())).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(404, 70)).IsNotFound.Should().BeTrue();
        (await _service.SetActiveAsync(404, 70, active: false)).IsNotFound.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_LocksBeforeReading()
    {
        List<string> calls = [];
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);
        _templates.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("read")).ReturnsAsync([]);

        await _service.CreateAsync(SurveyId, Request());

        calls.Should().StartWith(["lock", "read"]);
    }

    [Fact]
    public async Task CreateAsync_Valid_WritesRuleAndRows_AndReturnsNames()
    {
        var result = await _service.CreateAsync(SurveyId, Request());

        result.IsSuccess.Should().BeTrue();
        _writes.Should().Equal("add rule", "add conditions", "add actions");
        _rules.Verify(r => r.AddAsync(
            It.Is<SurveyFieldRule>(x => x.SurveyId == SurveyId && x.Name == "rule" && x.LogicalOperatorId == MatchAny && x.IsActive),
            It.IsAny<CancellationToken>()), Times.Once);
        result.Value.IsActive.Should().BeTrue();
        _conditions.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyFieldRuleCondition>>(c => c.Single().SurveyFieldRuleId == 70 && c.Single().ResponseId == 1),
            It.IsAny<CancellationToken>()), Times.Once);
        _actions.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyFieldRuleAction>>(a => a.Single().SurveyFieldRuleId == 70 && a.Single().QuestionId == Target),
            It.IsAny<CancellationToken>()), Times.Once);
        result.Value.SurveyFieldRuleId.Should().Be(70);
        result.Value.Conditions.Single().QuestionName.Should().Be("question 8");
        result.Value.Conditions.Single().ResponseName.Should().Be("Yes");
        result.Value.Actions.Single().QuestionName.Should().Be("question 9");
    }

    [Fact]
    public async Task CreateAsync_BrokenRow_FailsWithoutWriting()
    {
        var result = await _service.CreateAsync(SurveyId, Request(actions: [Action(NotOnSurvey, Show)]));

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateAsync_UnknownLogicalOperator_Fails()
    {
        var result = await _service.CreateAsync(SurveyId, Request(logicalOperatorId: Show));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Logical operator 30 does not exist.");
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_RuleOfAnotherSurvey_IsNotFound()
    {
        AddStoredRule().SurveyId = 6;

        (await _service.UpdateAsync(SurveyId, 70, Request())).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(SurveyId, 999, Request())).IsNotFound.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_LegacyRuleRenamed_KeepsEveryRow()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 777);
        AddStoredAction(2, NotOnSurvey, Show);
        AddStoredAction(3, NotOnSurvey, Show);

        var result = await _service.UpdateAsync(SurveyId, 70, new SaveSurveyFieldRuleDto
        {
            Name = "renamed",
            LogicalOperatorId = MatchAny,
            Conditions = [Condition(Source, Equal, responseId: 777)],
            Actions = [Action(NotOnSurvey, Show), Action(NotOnSurvey, Show)]
        });

        result.IsSuccess.Should().BeTrue();
        _writes.Should().Equal("update rule");
        _rules.Verify(r => r.UpdateAsync(It.Is<SurveyFieldRule>(x => x.Name == "renamed"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_Unchanged_WritesNothing()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        var result = await _service.UpdateAsync(SurveyId, 70, Request());

        result.IsSuccess.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_ReplacesOnlyDifferingRows()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: [Action(Target, Hide)]));

        result.Value.Should().Be(70);
        _writes.Should().Equal("delete actions", "add actions", "update rule");
        _actions.Verify(r => r.DeleteRangeAsync(
            It.Is<IReadOnlyList<SurveyFieldRuleAction>>(a => a.Single().Id == 2), It.IsAny<CancellationToken>()), Times.Once);
        _actions.Verify(r => r.AddRangeAsync(
            It.Is<IReadOnlyList<SurveyFieldRuleAction>>(a => a.Single().ActionId == Hide && a.Single().SurveyFieldRuleId == 70),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_BrokenNewRow_FailsWithoutWriting()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: [Action(Source, Show)]));

        result.IsFailure.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_UnchangedDeletedLogicalOperator_Succeeds()
    {
        AddStoredRule().LogicalOperatorId = 77;
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(logicalOperatorId: 77));

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_NewUnknownLogicalOperator_Fails()
    {
        AddStoredRule();

        var result = await _service.UpdateAsync(SurveyId, 70, Request(logicalOperatorId: 77));

        result.IsFailure.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_RuleDeletedMeanwhile_IsNotFound()
    {
        AddStoredRule();
        _rules.Setup(r => r.UpdateAsync(It.IsAny<SurveyFieldRule>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.UpdateAsync(SurveyId, 70, Request())).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_DisabledRule_StaysDisabled()
    {
        AddStoredRule().IsActive = false;
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        var result = await _service.UpdateAsync(SurveyId, 70, Request(actions: [Action(Target, Hide)]));

        result.IsSuccess.Should().BeTrue();
        _writes.Should().NotContain(["enable rule", "disable rule"]);
        _rules.Verify(r => r.UpdateAsync(It.Is<SurveyFieldRule>(x => !x.IsActive), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true, false, "disable rule")]
    [InlineData(false, true, "enable rule")]
    public async Task SetActiveAsync_Switch_WritesOnlyTheFlag(bool stored, bool requested, string write)
    {
        AddStoredRule().IsActive = stored;

        var result = await _service.SetActiveAsync(SurveyId, 70, requested);

        result.Value.Should().Be(70);
        _writes.Should().Equal(write);
        _rules.Verify(r => r.UpdateActiveAsync(
            It.Is<SurveyFieldRule>(x => x.Id == 70 && x.IsActive == requested), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetActiveAsync_AlreadyInThatState_WritesNothing(bool active)
    {
        AddStoredRule().IsActive = active;

        (await _service.SetActiveAsync(SurveyId, 70, active)).IsSuccess.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task SetActiveAsync_LocksBeforeReadingTheRule()
    {
        List<string> calls = [];
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);
        _rules.Setup(r => r.GetByIdAsync(70, It.IsAny<CancellationToken>())).Callback(() => calls.Add("read"))
            .ReturnsAsync(new SurveyFieldRule { SurveyFieldRuleId = 70, SurveyId = SurveyId });

        await _service.SetActiveAsync(SurveyId, 70, active: false);

        calls.Should().StartWith(["lock", "read"]);
    }

    [Fact]
    public async Task SetActiveAsync_OtherSurveyOrUnknown_IsNotFound()
    {
        AddStoredRule().SurveyId = 6;

        (await _service.SetActiveAsync(SurveyId, 70, active: false)).IsNotFound.Should().BeTrue();
        (await _service.SetActiveAsync(SurveyId, 999, active: false)).IsNotFound.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task SetActiveAsync_RuleDeletedMeanwhile_IsNotFound()
    {
        AddStoredRule();
        _rules.Setup(r => r.UpdateActiveAsync(It.IsAny<SurveyFieldRule>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.SetActiveAsync(SurveyId, 70, active: false)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_RemovesRowsThenRule()
    {
        AddStoredRule();
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        var result = await _service.DeleteAsync(SurveyId, 70);

        result.IsSuccess.Should().BeTrue();
        _writes.Should().Equal("delete conditions", "delete actions", "delete rule");
    }

    [Fact]
    public async Task DeleteAsync_AlreadyDeleted_Succeeds()
    {
        _rules.Setup(r => r.BelongsToSurveyAsync(70, SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.DeleteAsync(SurveyId, 70);

        result.IsSuccess.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteAsync_OtherSurveyOrUnknown_IsNotFound()
    {
        AddStoredRule().SurveyId = 6;

        (await _service.DeleteAsync(SurveyId, 70)).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(SurveyId, 999)).IsNotFound.Should().BeTrue();
        _writes.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetAsync_NoRules_IsEmpty()
    {
        (await _service.GetAsync(SurveyId)).Value.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_ReturnsEachRuleWithItsRows_AndEmptyNamesForGoneResponses()
    {
        AddStoredRule();
        _storedRules.Add(new SurveyFieldRule { SurveyFieldRuleId = 71, SurveyId = SurveyId, Name = "second", IsActive = false });
        AddStoredCondition(1, Source, Equal, responseId: 777);
        AddStoredAction(2, Target, Show);
        _storedActions.Add(new SurveyFieldRuleAction { SurveyFieldRuleActionId = 3, SurveyFieldRuleId = 71, QuestionId = Source, ActionId = Hide });

        var rules = (await _service.GetAsync(SurveyId)).Value;

        rules.Select(r => r.SurveyFieldRuleId).Should().Equal(70, 71);
        rules.Select(r => r.IsActive).Should().Equal(true, false);
        rules[0].Conditions.Single().Should().BeEquivalentTo(new SurveyFieldRuleConditionDto
        {
            SurveyFieldRuleConditionId = 1,
            QuestionId = Source,
            QuestionName = "question 8",
            ComparisonOperatorId = Equal,
            ResponseId = 777,
            ResponseName = string.Empty
        });
        rules[0].Actions.Single().SurveyFieldRuleActionId.Should().Be(2);
        rules[1].Conditions.Should().BeEmpty();
        rules[1].Actions.Single().ActionId.Should().Be(Hide);
    }

    [Fact]
    public async Task GetAsync_QueriesEachRepositoryOnce()
    {
        AddStoredRule();
        _storedRules.Add(new SurveyFieldRule { SurveyFieldRuleId = 71, SurveyId = SurveyId, Name = "second" });
        AddStoredCondition(1, Source, Equal, responseId: 1);
        AddStoredAction(2, Target, Show);

        await _service.GetAsync(SurveyId);

        _rules.Verify(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()), Times.Once);
        _conditions.Verify(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
        _actions.Verify(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
        _templates.Verify(r => r.GetQuestionInfosAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
        _responses.Verify(r => r.FindByIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static SaveSurveyFieldRuleDto Request(
        int logicalOperatorId = MatchAny, SurveyFieldRuleActionInputDto[]? actions = null)
    {
        return new SaveSurveyFieldRuleDto
        {
            Name = "rule",
            LogicalOperatorId = logicalOperatorId,
            Conditions = [Condition(Source, Equal, responseId: 1)],
            Actions = actions ?? [Action(Target, Show)]
        };
    }

    private static SurveyFieldRuleConditionInputDto Condition(int questionId, int operatorId, int? responseId = null)
    {
        return new SurveyFieldRuleConditionInputDto { QuestionId = questionId, ComparisonOperatorId = operatorId, ResponseId = responseId };
    }

    private static SurveyFieldRuleActionInputDto Action(int questionId, int actionId)
    {
        return new SurveyFieldRuleActionInputDto { QuestionId = questionId, ActionId = actionId };
    }

    private static SurveyCode Code(string group, int id, string name)
    {
        return new SurveyCode { GroupName = group, CodeId = id, Name = name };
    }

    private SurveyFieldRule AddStoredRule()
    {
        SurveyFieldRule rule = new() { SurveyFieldRuleId = 70, SurveyId = SurveyId, Name = "rule", LogicalOperatorId = MatchAny };
        _storedRules.Add(rule);
        return rule;
    }

    private void AddStoredCondition(int id, int questionId, int operatorId, int? responseId)
    {
        _storedConditions.Add(new SurveyFieldRuleCondition
        {
            SurveyFieldRuleConditionId = id,
            SurveyFieldRuleId = 70,
            QuestionId = questionId,
            ComparisonOperatorId = operatorId,
            ResponseId = responseId
        });
    }

    private static SurveyFieldRuleBranchInputDto Branch(string type, int? sectionId = null, SurveyRuleEndingDto? ending = null)
    {
        return new SurveyFieldRuleBranchInputDto { Type = type, SectionId = sectionId, Ending = ending };
    }

    private static SurveyFieldRuleEffectInputDto Effect(string type, int questionId, int? responseId = null, string? value = null)
    {
        return new SurveyFieldRuleEffectInputDto { Type = type, QuestionId = questionId, ResponseId = responseId, Value = value };
    }

    private void AddStoredEffect(int id, string type, int questionId)
    {
        _storedEffects.Add(new SurveyFieldRuleEffect
        {
            SurveyFieldRuleEffectId = id,
            SurveyFieldRuleId = 70,
            EffectType = type,
            QuestionId = questionId
        });
    }

    private void AddStoredBranch(int id, string type, int? sectionId)
    {
        _storedBranches.Add(new SurveyFieldRuleBranch
        {
            SurveyFieldRuleBranchId = id,
            SurveyFieldRuleId = 70,
            BranchType = type,
            SectionId = sectionId
        });
    }

    private void AddStoredAction(int id, int questionId, int actionId)
    {
        _storedActions.Add(new SurveyFieldRuleAction
        {
            SurveyFieldRuleActionId = id,
            SurveyFieldRuleId = 70,
            QuestionId = questionId,
            ActionId = actionId
        });
    }
}
