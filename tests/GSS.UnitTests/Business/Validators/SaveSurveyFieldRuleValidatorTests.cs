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
