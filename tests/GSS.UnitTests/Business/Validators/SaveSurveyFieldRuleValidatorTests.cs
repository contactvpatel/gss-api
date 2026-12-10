using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SaveSurveyFieldRuleValidatorTests
{
    private readonly SaveSurveyFieldRuleDtoValidator _validator = new();

    [Fact]
    public void AcceptsTheLongestValuesAndWesternEuropeanText()
    {
        var rule = Rule() with
        {
            Name = new string('n', 48) + "é€",
            Conditions = [Condition() with { ResponseId = null, ResponseValue = new string('v', 500) }]
        };

        _validator.Validate(rule).IsValid.Should().BeTrue();
        _validator.Validate(Rule() with
        {
            Conditions = [.. Enumerable.Repeat(Condition(), 1000)],
            Actions = [.. Enumerable.Repeat(Action(), 1000)]
        }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(null)]
    [InlineData("નિયમ")]
    [InlineData("123456789012345678901234567890123456789012345678901")]
    public void RejectsABadName(string? name)
    {
        _validator.Validate(Rule() with { Name = name! }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void RejectsAMissingLogicalOperator()
    {
        _validator.Validate(Rule() with { LogicalOperatorId = 0 }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void RejectsMissingEmptyNullOrTooManyRows()
    {
        Check(Rule() with { Conditions = null! });
        Check(Rule() with { Conditions = [] });
        Check(Rule() with { Conditions = [null!] });
        Check(Rule() with { Conditions = [.. Enumerable.Repeat(Condition(), 1001)] });
        Check(Rule() with { Actions = null! });
        Check(Rule() with { Actions = [] });
        Check(Rule() with { Actions = [null!] });
        Check(Rule() with { Actions = [.. Enumerable.Repeat(Action(), 1001)] });
    }

    [Fact]
    public void RejectsABadCondition()
    {
        Check(Rule() with { Conditions = [Condition() with { QuestionId = 0 }] });
        Check(Rule() with { Conditions = [Condition() with { ComparisonOperatorId = 0 }] });
        Check(Rule() with { Conditions = [Condition() with { ResponseId = 0 }] });
        Check(Rule() with { Conditions = [Condition() with { ResponseValue = new string('v', 501) }] });
        Check(Rule() with { Conditions = [Condition() with { ResponseValue = "જવાબ" }] });
    }

    [Fact]
    public void RejectsABadAction()
    {
        Check(Rule() with { Actions = [Action() with { QuestionId = 0 }] });
        Check(Rule() with { Actions = [Action() with { ActionId = 0 }] });
    }

    [Fact]
    public void AcceptsBranchesWithoutActions_AndAnEnding()
    {
        _validator.Validate(Rule() with
        {
            Actions = [],
            Branches =
            [
                new SurveyFieldRuleBranchInputDto { Type = "ShowSection", SectionId = 3 },
                new SurveyFieldRuleBranchInputDto { Type = "HideSection", SectionId = 4 },
                new SurveyFieldRuleBranchInputDto { Type = "GoToSection", SectionId = 5 },
                new SurveyFieldRuleBranchInputDto
                {
                    Type = "EndSurvey",
                    Ending = new SurveyRuleEndingDto
                    {
                        Heading = new string('h', 120),
                        Message = new string('m', 1000),
                        Translations = new Dictionary<string, SurveyThankYouTranslationDto> { ["gu"] = new() { Heading = "આભાર" } }
                    }
                }
            ]
        }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void RejectsARuleWithNothingToDo()
    {
        // Without branches the stored ones are kept, so an action is needed here; empty branches remove them.
        Check(Rule() with { Actions = [] });
        Check(Rule() with { Actions = [], Branches = [] });
        _validator.Validate(Rule() with { Branches = [] }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void RejectsABadBranch()
    {
        Check(Rule() with { Branches = [null!] });
        Check(Rule() with { Branches = [.. Enumerable.Repeat(new SurveyFieldRuleBranchInputDto { Type = "EndSurvey" }, 1001)] });
        Check(Rule() with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "Jump", SectionId = 3 }] });
        Check(Rule() with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "showSection", SectionId = 3 }] });
        Check(Rule() with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "GoToSection" }] });
        Check(Rule() with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "GoToSection", SectionId = 0 }] });
        Check(Rule() with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "EndSurvey", SectionId = 3 }] });
        Check(Rule() with
        {
            Branches = [new SurveyFieldRuleBranchInputDto { Type = "ShowSection", SectionId = 3, Ending = new SurveyRuleEndingDto { Heading = "x" } }]
        });
    }

    [Fact]
    public void AcceptsEffectsWithoutActions()
    {
        _validator.Validate(Rule() with
        {
            Actions = [],
            Effects =
            [
                Effect("Require"),
                Effect("Enable"),
                Effect("Disable"),
                Effect("SetValue") with { ResponseId = 4 },
                Effect("SetValue") with { Value = new string('v', 500) }
            ]
        }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void RejectsABadEffect()
    {
        Check(Rule() with { Actions = [], Effects = [] });
        Check(Rule() with { Effects = [null!] });
        Check(Rule() with { Effects = [.. Enumerable.Repeat(Effect("Require"), 1001)] });
        Check(Rule() with { Effects = [Effect("Hide")] });
        Check(Rule() with { Effects = [Effect("require")] });
        Check(Rule() with { Effects = [Effect("Require") with { QuestionId = 0 }] });
        Check(Rule() with { Effects = [Effect("Require") with { Value = "x" }] });
        Check(Rule() with { Effects = [Effect("Disable") with { ResponseId = 4 }] });
        Check(Rule() with { Effects = [Effect("SetValue")] });
        Check(Rule() with { Effects = [Effect("SetValue") with { Value = " " }] });
        Check(Rule() with { Effects = [Effect("SetValue") with { ResponseId = 4, Value = "x" }] });
        Check(Rule() with { Effects = [Effect("SetValue") with { ResponseId = 0 }] });
        Check(Rule() with { Effects = [Effect("SetValue") with { Value = new string('v', 501) }] });
    }

    private static SurveyFieldRuleEffectInputDto Effect(string type)
    {
        return new SurveyFieldRuleEffectInputDto { Type = type, QuestionId = 9 };
    }

    [Fact]
    public void RejectsABadEnding()
    {
        Check(Ending(new SurveyRuleEndingDto { Heading = " " }));
        Check(Ending(new SurveyRuleEndingDto { Heading = new string('h', 121) }));
        Check(Ending(new SurveyRuleEndingDto { Heading = "h", Message = new string('m', 1001) }));
        Check(Ending(new SurveyRuleEndingDto
        {
            Heading = "h",
            Translations = new Dictionary<string, SurveyThankYouTranslationDto> { ["fr"] = new() { Heading = "Merci" } }
        }));
        Check(Ending(new SurveyRuleEndingDto
        {
            Heading = "h",
            Translations = new Dictionary<string, SurveyThankYouTranslationDto> { ["gu"] = new() { Heading = "" } }
        }));
    }

    private static SaveSurveyFieldRuleDto Ending(SurveyRuleEndingDto ending)
    {
        return Rule() with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "EndSurvey", Ending = ending }] };
    }

    private void Check(SaveSurveyFieldRuleDto rule)
    {
        _validator.Validate(rule).IsValid.Should().BeFalse();
    }

    private static SaveSurveyFieldRuleDto Rule()
    {
        return new SaveSurveyFieldRuleDto { Name = "rule", LogicalOperatorId = 32, Conditions = [Condition()], Actions = [Action()] };
    }

    private static SurveyFieldRuleConditionInputDto Condition()
    {
        return new SurveyFieldRuleConditionInputDto { QuestionId = 8, ComparisonOperatorId = 34, ResponseId = 1 };
    }

    private static SurveyFieldRuleActionInputDto Action()
    {
        return new SurveyFieldRuleActionInputDto { QuestionId = 9, ActionId = 30 };
    }
}
