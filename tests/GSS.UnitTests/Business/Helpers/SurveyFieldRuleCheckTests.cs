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

    private const int First = 100;
    private const int Second = 200;
    private const int Third = 300;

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
        new HashSet<int> { Show, Hide },
        SurveySectionLayout.From(
        [
            new SurveyTemplate { SurveyTemplateId = 1, QuestionId = CheckBox, QuestionOrder = 1, SectionId = First },
            new SurveyTemplate { SurveyTemplateId = 2, QuestionId = DropDown, QuestionOrder = 2, SectionId = First },
            new SurveyTemplate { SurveyTemplateId = 3, QuestionId = TextBox, QuestionOrder = 3, SectionId = Second },
            new SurveyTemplate { SurveyTemplateId = 4, QuestionId = Target, QuestionOrder = 4, SectionId = Third }
        ]));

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

    [Theory]
    [InlineData("ShowSection", Second)]
    [InlineData("HideSection", Third)]
    [InlineData("GoToSection", Second)]
    [InlineData("GoToSection", Third)]
    public void NewBranch_FollowingTheRules_IsAccepted(string type, int sectionId)
    {
        var rule = Rule([Condition(DropDown, Equal, 3)], []) with { Branches = [Branch(type, sectionId)] };

        SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, [], []), Context).Should().BeNull();
    }

    [Fact]
    public void GoTo_DecidedAtTheLastConditionsSection()
    {
        // A condition in the second section: the rule is decided there, so it can only go on to the third.
        var rule = Rule([Condition(DropDown, Equal, 3), Condition(TextBox, Equal, null, "x")], [])
            with
        { Branches = [Branch("GoToSection", Second)] };

        AssertInvalid(rule, "Section 200 does not come after the rule's questions, so the rule cannot go to it.");
    }

    [Fact]
    public void TwoJumps_AreInvalid()
    {
        var rule = Rule([Condition(DropDown, Equal, 3)], [])
            with
        { Branches = [Branch("GoToSection", Third), Branch("EndSurvey", null)] };

        AssertInvalid(rule, "A rule can go to one section or end the survey, not more.");
    }

    [Fact]
    public void TwoBranchesOnASection_AreInvalid()
    {
        var rule = Rule([Condition(DropDown, Equal, 3)], [])
            with
        { Branches = [Branch("ShowSection", Third), Branch("GoToSection", Third)] };

        AssertInvalid(rule, "Section 300 has more than one branch in the rule.");
    }

    [Fact]
    public void ShowingTheConditionsSection_IsInvalid()
    {
        var rule = Rule([Condition(DropDown, Equal, 3)], []) with { Branches = [Branch("ShowSection", First)] };

        AssertInvalid(rule, "Section 100 holds a question of the rule's conditions, so the rule cannot show or hide it.");
    }

    [Fact]
    public void StoredBranchSentUnchanged_IsNotChecked()
    {
        SurveyFieldRuleCondition[] conditions = [Stored(1, DropDown, Equal, responseId: 3)];
        SurveyFieldRuleBranch[] branches =
        [
            new() { SurveyFieldRuleBranchId = 5, BranchType = "ShowSection", SectionId = 999 },
            new() { SurveyFieldRuleBranchId = 6, BranchType = "EndSurvey", EndingJson = SurveyRuleEndings.Serialize(Ending) }
        ];
        var rule = Rule([Condition(DropDown, Equal, 3)], [])
            with
        { Branches = [Branch("ShowSection", 999), Branch("EndSurvey", null) with { Ending = Ending }] };

        var changes = SurveyFieldRuleCheck.Match(rule, conditions, [], branches);

        changes.IsEmpty.Should().BeTrue();
        SurveyFieldRuleCheck.Check(rule, changes, Context).Should().BeNull();
    }

    [Fact]
    public void Match_ChangedEnding_IsNewAndTheStoredOneRemoved()
    {
        SurveyFieldRuleBranch stored = new() { SurveyFieldRuleBranchId = 6, BranchType = "EndSurvey", EndingJson = SurveyRuleEndings.Serialize(Ending) };
        var rule = Rule([Condition(DropDown, Equal, 3)], [])
            with
        { Branches = [Branch("EndSurvey", null) with { Ending = Ending with { Message = "changed" } }] };

        var changes = SurveyFieldRuleCheck.Match(rule, [], [], [stored]);

        changes.NewBranches.Should().ContainSingle().Which.Ending!.Message.Should().Be("changed");
        changes.RemovedBranches.Should().Equal(stored);
    }

    [Fact]
    public void Match_WithoutRequestedBranches_KeepsTheStoredOnes()
    {
        SurveyFieldRuleBranch stored = new() { SurveyFieldRuleBranchId = 6, BranchType = "EndSurvey" };
        var rule = Rule([Condition(DropDown, Equal, 3)], [Action(Target, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, [], [], [stored]);

        changes.NewBranches.Should().BeEmpty();
        changes.RemovedBranches.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Require", NotOnSurvey, null, null, "Question 99 is not on the survey.")]
    [InlineData("SetValue", DropDown, 1, null, "Question 9 needs one of its responses.")]
    [InlineData("SetValue", TextBox, null, null, "Question 10 needs a value.")]
    [InlineData("SetValue", Number, null, "abc", "Question 12: Enter a whole number.")]
    [InlineData("SetValue", Decimal, null, "1.234", "Question 13: Enter a number with at most 2 decimal places.")]
    [InlineData("SetValue", DateQuestion, null, "01/02/2026", "Question 14 is a Date question, which a rule cannot give an answer.")]
    public void NewEffect_BreakingARule_IsInvalid(string type, int questionId, int? responseId, string? value, string message)
    {
        AssertEffectInvalid([Effect(type, questionId, responseId, value)], message);
    }

    [Theory]
    [InlineData("SetValue", DropDown, 3, null)]
    [InlineData("SetValue", TextBox, null, "hello")]
    [InlineData("SetValue", Number, null, "42")]
    [InlineData("SetValue", Decimal, null, "1.25")]
    [InlineData("Require", DateQuestion, null, null)]
    [InlineData("Disable", TextBox, null, null)]
    public void NewEffect_FollowingTheRules_IsAccepted(string type, int questionId, int? responseId, string? value)
    {
        var rule = EffectRule([Effect(type, questionId, responseId, value)]);

        SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, [], [], [], []), EffectContext).Should().BeNull();
    }

    [Fact]
    public void SameEffectTwiceOnAQuestion_IsInvalid()
    {
        AssertEffectInvalid([Effect("Require", TextBox), Effect("Require", TextBox)], "Question 10 has the action Require more than once in the rule.");
    }

    [Fact]
    public void EnablingAndDisablingAQuestion_IsInvalid()
    {
        AssertEffectInvalid([Effect("Enable", TextBox), Effect("Disable", TextBox)], "Question 10 cannot be both enabled and disabled by one rule.");
    }

    [Fact]
    public void EffectOnAConditionsQuestion_IsInvalid()
    {
        AssertEffectInvalid([Effect("Require", CheckBox)], "Question 8 cannot be both a condition and an action of one rule.");
    }

    [Fact]
    public void NewConditionOnAnEffectsQuestion_IsInvalid()
    {
        var rule = EffectRule([Effect("Disable", DropDown)]) with { Conditions = [Condition(DropDown, Equal, 3)] };

        SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, [], [], [], []), EffectContext)!.Message
            .Should().Be("Question 9 cannot be both a condition and an action of one rule.");
    }

    [Fact]
    public void Match_StoredEffectSentUnchanged_IsNotNew_AndBlankValueIsNone()
    {
        SurveyFieldRuleEffect stored = new() { SurveyFieldRuleEffectId = 6, EffectType = "SetValue", QuestionId = TextBox, Value = "hi" };
        SurveyFieldRuleEffect blank = new() { SurveyFieldRuleEffectId = 7, EffectType = "Require", QuestionId = TextBox, Value = " " };
        var rule = EffectRule([Effect("SetValue", TextBox, value: "hi"), Effect("Require", TextBox)]);

        var changes = SurveyFieldRuleCheck.Match(rule, [], [], [], [stored, blank]);

        changes.NewEffects.Should().BeEmpty();
        changes.RemovedEffects.Should().BeEmpty();
    }

    [Fact]
    public void Match_WithoutRequestedEffects_KeepsTheStoredOnes()
    {
        SurveyFieldRuleEffect stored = new() { SurveyFieldRuleEffectId = 6, EffectType = "Require", QuestionId = TextBox };
        var rule = Rule([Condition(DropDown, Equal, 3)], [Action(Target, Show)]);

        var changes = SurveyFieldRuleCheck.Match(rule, [], [], [], [stored]);

        changes.NewEffects.Should().BeEmpty();
        changes.RemovedEffects.Should().BeEmpty();
        changes.IsEmpty.Should().BeFalse();
    }

    private const int Number = 12;
    private const int Decimal = 13;
    private const int DateQuestion = 14;

    private static readonly SurveyFieldRuleContext EffectContext = Context with
    {
        QuestionTypes = new Dictionary<int, string>(Context.QuestionTypes)
        {
            [Number] = "Number",
            [Decimal] = "Decimal",
            [DateQuestion] = "Date"
        },
        Settings = new Dictionary<int, QuestionSettingsDto?> { [Decimal] = new() { DecimalPlaces = 2 } }
    };

    private static SurveyFieldRuleEffectInputDto Effect(string type, int questionId, int? responseId = null, string? value = null)
    {
        return new SurveyFieldRuleEffectInputDto { Type = type, QuestionId = questionId, ResponseId = responseId, Value = value };
    }

    private static SaveSurveyFieldRuleDto EffectRule(SurveyFieldRuleEffectInputDto[] effects)
    {
        return Rule([Condition(CheckBox, Contains, 1)], []) with { Effects = effects };
    }

    private static void AssertEffectInvalid(SurveyFieldRuleEffectInputDto[] effects, string message)
    {
        var rule = EffectRule(effects);
        var violation = SurveyFieldRuleCheck.Check(rule, SurveyFieldRuleCheck.Match(rule, [], [], [], []), EffectContext);

        violation.Should().NotBeNull();
        violation!.Message.Should().Be(message);
    }

    private static readonly SurveyRuleEndingDto Ending = new() { Heading = "Done", Message = "Bye" };

    private static SurveyFieldRuleBranchInputDto Branch(string type, int? sectionId)
    {
        return new SurveyFieldRuleBranchInputDto { Type = type, SectionId = sectionId };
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
