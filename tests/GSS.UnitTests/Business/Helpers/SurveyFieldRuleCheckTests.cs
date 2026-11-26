using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyFieldRuleCheckTests
{
    private const int CheckBox = 8;
    private const int DropDown = 9;
    private const int TextBox = 10;
    private const int Target = 11;
    private const int NotOnSurvey = 99;

    private const int Equal = 34;
    private const int NotEqual = 35;
    private const int Contains = 36;
    private const int Show = 30;
    private const int Hide = 31;

    private static readonly SurveyFieldRuleContext Context = new(
        new Dictionary<int, string>
        {
            [CheckBox] = "Multiple CheckBox",
            [DropDown] = "Drop Down",
            [TextBox] = "Text Box",
            [Target] = "Drop Down"
        },
        new Dictionary<int, IReadOnlySet<int>>
        {
            [CheckBox] = new HashSet<int> { 1, 2 },
            [DropDown] = new HashSet<int> { 3, 4 }
        },
        new Dictionary<int, string> { [Equal] = "Equal", [NotEqual] = "Not Equal", [Contains] = "Contains", [37] = "Not Contains" },
        new HashSet<int> { Show, Hide });

    [Fact]
    public void LegacyRowsSentUnchanged_AreNotChecked()
    {
        SurveyFieldRuleCondition[] conditions = [Stored(1, CheckBox, Equal, responseId: 1)];
        SurveyFieldRuleAction[] actions = [StoredAction(5, NotOnSurvey, Show), StoredAction(6, NotOnSurvey, Show)];
        var rule = Rule(
            [Condition(CheckBox, Equal, responseId: 1)],
            [Action(NotOnSurvey, Show), Action(NotOnSurvey, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, conditions, actions);

        changes.NewConditions.Should().BeEmpty();
        changes.NewActions.Should().BeEmpty();
        changes.RemovedConditions.Should().BeEmpty();
        changes.RemovedActions.Should().BeEmpty();
        SurveyFieldRuleCheck.Check(rule, changes, Context).Should().BeNull();
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(null, "")]
    [InlineData("  ", null)]
    public void BlankAndMissingResponseValue_AreTheSameRow(string? stored, string? requested)
    {
        SurveyFieldRuleCondition[] conditions = [Stored(1, DropDown, Equal, responseId: 3, value: stored)];
        var rule = Rule([Condition(DropDown, Equal, responseId: 3, value: requested)], [Action(Target, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, conditions, []);

        changes.NewConditions.Should().BeEmpty();
        changes.RemovedConditions.Should().BeEmpty();
    }

    [Fact]
    public void Match_NewRow_CarriesNoBlankValue()
    {
        var rule = Rule([Condition(DropDown, Equal, responseId: 3, value: " ")], [Action(Target, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, [], []);

        changes.NewConditions.Should().ContainSingle().Which.ResponseValue.Should().BeNull();
    }

    [Fact]
    public void Match_PairsEachStoredRowOnce()
    {
        SurveyFieldRuleAction[] actions = [StoredAction(5, Target, Show)];
        var rule = Rule([Condition(DropDown, Equal, responseId: 3)], [Action(Target, Show), Action(Target, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, [], actions);

        changes.NewActions.Should().ContainSingle();
        changes.RemovedActions.Should().BeEmpty();
        SurveyFieldRuleCheck.Check(rule, changes, Context)!.Message.Should().Be("Question 11 has more than one action in the rule.");
    }

    [Fact]
    public void Match_ChangedRow_IsNewAndTheStoredOneRemoved()
    {
        SurveyFieldRuleCondition[] conditions = [Stored(1, DropDown, Equal, responseId: 3)];
        SurveyFieldRuleAction[] actions = [StoredAction(5, Target, Show), StoredAction(6, TextBox, Show)];
        var rule = Rule([Condition(DropDown, Equal, responseId: 4)], [Action(Target, Hide), Action(TextBox, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, conditions, actions);

        changes.NewConditions.Should().ContainSingle().Which.ResponseId.Should().Be(4);
        changes.RemovedConditions.Select(c => c.Id).Should().Equal(1);
        changes.NewActions.Should().ContainSingle().Which.ActionId.Should().Be(Hide);
        changes.RemovedActions.Select(a => a.Id).Should().Equal(5);
        SurveyFieldRuleCheck.Check(rule, changes, Context).Should().BeNull();
    }

    [Theory]
    [InlineData(NotOnSurvey, Equal, 3, null, "Question 99 is not on the survey.")]
    [InlineData(DropDown, 77, 3, null, "Comparison operator 77 does not exist.")]
    [InlineData(CheckBox, Equal, 1, null, "Question 8 does not allow the operator Equal.")]
    [InlineData(DropDown, Contains, 3, null, "Question 9 does not allow the operator Contains.")]
    [InlineData(DropDown, Equal, null, null, "Question 9 needs one of its responses.")]
    [InlineData(DropDown, Equal, null, "typed", "Question 9 needs one of its responses.")]
    [InlineData(DropDown, Equal, 1, null, "Question 9 needs one of its responses.")]
    [InlineData(DropDown, Equal, 3, "typed", "Question 9 needs one of its responses.")]
    [InlineData(TextBox, Equal, null, null, "Question 10 needs a response value.")]
    [InlineData(TextBox, Equal, 3, null, "Question 10 needs a response value.")]
    [InlineData(TextBox, Equal, 3, "typed", "Question 10 needs a response value.")]
    public void NewCondition_BreakingARule_IsInvalid(int questionId, int operatorId, int? responseId, string? value, string message)
    {
        AssertInvalid(Rule([Condition(questionId, operatorId, responseId, value)], [Action(Target, Show)]), message);
    }

    [Theory]
    [InlineData(NotOnSurvey, Show, "Question 99 is not on the survey.")]
    [InlineData(Target, 77, "Action 77 does not exist.")]
    public void NewAction_BreakingARule_IsInvalid(int questionId, int actionId, string message)
    {
        AssertInvalid(Rule([Condition(DropDown, Equal, responseId: 3)], [Action(questionId, actionId)]), message);
    }

    [Fact]
    public void TwoNewActionsOnOneQuestion_AreInvalid()
    {
        AssertInvalid(
            Rule([Condition(DropDown, Equal, responseId: 3)], [Action(Target, Show), Action(Target, Hide)]),
            "Question 11 has more than one action in the rule.");
    }

    [Fact]
    public void QuestionOnBothSides_IsInvalid()
    {
        AssertInvalid(
            Rule([Condition(DropDown, Equal, responseId: 3)], [Action(DropDown, Show)]),
            "Question 9 cannot be both a condition and an action of one rule.");
    }

    [Fact]
    public void NewActionOnAStoredConditionsQuestion_IsInvalid()
    {
        SurveyFieldRuleCondition[] conditions = [Stored(1, DropDown, Equal, responseId: 3)];
        var rule = Rule([Condition(DropDown, Equal, responseId: 3)], [Action(DropDown, Show)]);

        var violation = SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, conditions, []), Context);

        violation!.Message.Should().Be("Question 9 cannot be both a condition and an action of one rule.");
    }

    [Theory]
    [InlineData(CheckBox, Contains, 1, null)]
    [InlineData(CheckBox, 37, 2, null)]
    [InlineData(DropDown, NotEqual, 4, null)]
    [InlineData(TextBox, Equal, null, "typed")]
    public void NewCondition_FollowingTheRules_IsAccepted(int questionId, int operatorId, int? responseId, string? value)
    {
        var rule = Rule([Condition(questionId, operatorId, responseId, value)], [Action(Target, Show)]);

        SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, [], []), Context).Should().BeNull();
    }

    private static void AssertInvalid(SaveSurveyFieldRuleDto rule, string message)
    {
        var violation = SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, [], []), Context);

        violation.Should().NotBeNull();
        violation!.Message.Should().Be(message);
        violation.IsConflict.Should().BeFalse();
    }

    private static SaveSurveyFieldRuleDto Rule(
        SurveyFieldRuleConditionInputDto[] conditions, SurveyFieldRuleActionInputDto[] actions)
    {
        return new SaveSurveyFieldRuleDto { Name = "rule", LogicalOperatorId = 32, Conditions = conditions, Actions = actions };
    }

    private static SurveyFieldRuleConditionInputDto Condition(int questionId, int operatorId, int? responseId = null, string? value = null)
    {
        return new SurveyFieldRuleConditionInputDto
        {
            QuestionId = questionId,
            ComparisonOperatorId = operatorId,
            ResponseId = responseId,
            ResponseValue = value
        };
    }

    private static SurveyFieldRuleActionInputDto Action(int questionId, int actionId)
    {
        return new SurveyFieldRuleActionInputDto { QuestionId = questionId, ActionId = actionId };
    }

    private static SurveyFieldRuleCondition Stored(int id, int questionId, int operatorId, int? responseId = null, string? value = null)
    {
        return new SurveyFieldRuleCondition
        {
            SurveyFieldRuleConditionId = id,
            QuestionId = questionId,
            ComparisonOperatorId = operatorId,
            ResponseId = responseId,
            ResponseValue = value
        };
    }

    private static SurveyFieldRuleAction StoredAction(int id, int questionId, int actionId)
    {
        return new SurveyFieldRuleAction { SurveyFieldRuleActionId = id, QuestionId = questionId, ActionId = actionId };
    }
}
