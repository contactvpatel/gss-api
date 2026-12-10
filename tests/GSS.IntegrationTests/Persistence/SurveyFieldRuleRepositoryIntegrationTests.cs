using Dapper;
using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>The field rule repositories on the real legacy rule tables.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyFieldRuleRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const int Department = 30;

    private sealed record Seed(
        SurveyFieldRuleRepository Rules,
        SurveyFieldRuleConditionRepository Conditions,
        SurveyFieldRuleActionRepository Actions,
        int Survey,
        int OtherSurvey,
        int Question,
        int Response);

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int survey = await InsertSurveyAsync(subType);
        int otherSurvey = await InsertSurveyAsync(subType);
        int question = await InsertAsync(
            $"INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'q', 1, {Department}, 0, 1, 1)");
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Yes', {Department}, 0, 1, 1)");
        return new Seed(
            fixture.CreateRepository<SurveyFieldRuleRepository>(),
            fixture.CreateRepository<SurveyFieldRuleConditionRepository>(),
            fixture.CreateRepository<SurveyFieldRuleActionRepository>(),
            survey,
            otherSurvey,
            question,
            response);
    }

    [Fact]
    public async Task AddAndUpdate_RoundTripRulesAndRows()
    {
        var seed = await ArrangeAsync();
        SurveyFieldRule rule = NewRule(seed.Survey, new string('n', 50));
        await seed.Rules.AddAsync(rule);
        SurveyFieldRuleCondition picked = new()
        {
            SurveyFieldRuleId = rule.Id,
            QuestionId = seed.Question,
            ComparisonOperatorId = 34,
            ResponseId = seed.Response
        };
        SurveyFieldRuleCondition typed = new()
        {
            SurveyFieldRuleId = rule.Id,
            QuestionId = seed.Question,
            ComparisonOperatorId = 35,
            ResponseValue = new string('v', 500)
        };
        SurveyFieldRuleAction action = new() { SurveyFieldRuleId = rule.Id, ActionId = 30, QuestionId = seed.Question };

        await seed.Conditions.AddRangeAsync([picked, typed]);
        await seed.Actions.AddRangeAsync([action]);

        (await seed.Rules.GetByIdAsync(rule.Id)).Should().BeEquivalentTo(rule, o => o.Excluding(r => r.Created).Excluding(r => r.LastUpdated));
        var conditions = await seed.Conditions.GetByRulesAsync([rule.Id]);
        conditions.Should().BeEquivalentTo([picked, typed], o => o
            .WithStrictOrdering().Excluding(c => c.Created).Excluding(c => c.LastUpdated));
        (await seed.Actions.GetByRulesAsync([rule.Id])).Should().ContainSingle().Which.Should()
            .BeEquivalentTo(action, o => o.Excluding(a => a.Created).Excluding(a => a.LastUpdated));

        rule.Name = "renamed";
        rule.LogicalOperatorId = 33;
        (await seed.Rules.UpdateAsync(rule)).Should().BeTrue();

        var updated = (await seed.Rules.GetByIdAsync(rule.Id))!;
        updated.Name.Should().Be("renamed");
        updated.LogicalOperatorId.Should().Be(33);
        updated.SurveyId.Should().Be(seed.Survey);
    }

    [Fact]
    public async Task UpdateActiveAsync_WritesOnlyTheFlag_AndUpdateAsyncKeepsIt()
    {
        var seed = await ArrangeAsync();
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        (await seed.Rules.GetByIdAsync(rule.Id))!.IsActive.Should().BeTrue();

        SurveyFieldRule stale = (await seed.Rules.GetByIdAsync(rule.Id))!;
        rule.Name = "not written";
        rule.IsActive = false;
        (await seed.Rules.UpdateActiveAsync(rule)).Should().BeTrue();

        var disabled = (await seed.Rules.GetByIdAsync(rule.Id))!;
        disabled.IsActive.Should().BeFalse();
        disabled.Name.Should().Be("a");

        // A save holding the rule as it was before the switch leaves the flag alone.
        stale.Name = "renamed";
        (await seed.Rules.UpdateAsync(stale)).Should().BeTrue();
        var renamed = (await seed.Rules.GetByIdAsync(rule.Id))!;
        (renamed.Name, renamed.IsActive).Should().Be(("renamed", false));
    }

    [Fact]
    public async Task UpdateActiveAsync_DeletedRule_IsFalse()
    {
        var seed = await ArrangeAsync();
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        await seed.Rules.DeleteAsync(rule);

        rule.IsActive = false;
        (await seed.Rules.UpdateActiveAsync(rule)).Should().BeFalse();
    }

    [Fact]
    public async Task LegacyInsertWithoutTheFlag_IsActive_AndBatchInsertKeepsIt()
    {
        var seed = await ArrangeAsync();
        int legacy = await InsertAsync($@"
            INSERT INTO [dbo].[SurveyFieldRule] ([SurveyId], [Name], [LogicalOperatorId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({seed.Survey}, 'legacy', 32, 0, 1, 1)");
        SurveyFieldRule off = NewRule(seed.Survey, "off");
        off.IsActive = false;
        await seed.Rules.AddRangeAsync([off]);

        var rules = await seed.Rules.GetBySurveyAsync(seed.Survey);

        rules.Select(r => (r.Id, r.IsActive)).Should().Equal((legacy, true), (off.Id, false));
    }

    [Fact]
    public async Task GetBySurveyAsync_OrdersByName_SkipsDeletedAndOtherSurveys()
    {
        var seed = await ArrangeAsync();
        SurveyFieldRule second = NewRule(seed.Survey, "b");
        SurveyFieldRule first = NewRule(seed.Survey, "a");
        SurveyFieldRule deleted = NewRule(seed.Survey, "gone");
        SurveyFieldRule other = NewRule(seed.OtherSurvey, "other");
        await seed.Rules.AddRangeAsync([second, first, deleted, other]);
        await seed.Rules.DeleteAsync(deleted);

        var rules = await seed.Rules.GetBySurveyAsync(seed.Survey);

        rules.Select(r => r.Name).Should().Equal("a", "b");
    }

    [Fact]
    public async Task BelongsToSurveyAsync_CountsDeleted_NotOtherSurveys()
    {
        var seed = await ArrangeAsync();
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        await seed.Rules.DeleteAsync(rule);

        (await seed.Rules.BelongsToSurveyAsync(rule.Id, seed.Survey)).Should().BeTrue();
        (await seed.Rules.BelongsToSurveyAsync(rule.Id, seed.OtherSurvey)).Should().BeFalse();
        (await seed.Rules.BelongsToSurveyAsync(999999, seed.Survey)).Should().BeFalse();
    }

    [Fact]
    public async Task Branches_RoundTrip_WithUnicodeEndings_AndSkipDeleted()
    {
        var seed = await ArrangeAsync();
        int section = await InsertAsync(
            $"INSERT INTO [dbo].[Section] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Follow-up', {Department}, 0, 1, 1)");
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        var branches = fixture.CreateRepository<SurveyFieldRuleBranchRepository>();
        SurveyFieldRuleBranch show = new() { SurveyFieldRuleId = rule.Id, BranchType = "ShowSection", SectionId = section };
        SurveyFieldRuleBranch goTo = new() { SurveyFieldRuleId = rule.Id, BranchType = "GoToSection", SectionId = section };
        SurveyFieldRuleBranch end = new()
        {
            SurveyFieldRuleId = rule.Id,
            BranchType = "EndSurvey",
            EndingJson = """{"heading":"આભાર","message":"","translations":{}}"""
        };

        await branches.AddRangeAsync([show, goTo, end]);
        await branches.DeleteAsync(goTo);

        (await branches.GetByRulesAsync([rule.Id])).Should().BeEquivalentTo(
            [show, end], o => o.WithStrictOrdering().Excluding(b => b.Created).Excluding(b => b.LastUpdated));
        (await branches.GetByRulesAsync([])).Should().BeEmpty();
    }

    [Theory]
    [InlineData("EndSurvey", true, null)]
    [InlineData("ShowSection", false, null)]
    [InlineData("ShowSection", true, """{"heading":"x"}""")]
    [InlineData("Jump", true, null)]
    public async Task Branches_TheTableRefusesABrokenRow(string type, bool withSection, string? endingJson)
    {
        var seed = await ArrangeAsync();
        int section = await InsertAsync(
            $"INSERT INTO [dbo].[Section] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N's', {Department}, 0, 1, 1)");
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        var branches = fixture.CreateRepository<SurveyFieldRuleBranchRepository>();

        var add = () => branches.AddAsync(new SurveyFieldRuleBranch
        {
            SurveyFieldRuleId = rule.Id,
            BranchType = type,
            SectionId = withSection ? section : null,
            EndingJson = endingJson
        });

        (await add.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);
    }

    [Fact]
    public async Task Effects_RoundTrip_WithUnicodeValues_AndSkipDeleted()
    {
        var seed = await ArrangeAsync();
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Yes', {Department}, 0, 1, 1)");
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        var effects = fixture.CreateRepository<SurveyFieldRuleEffectRepository>();
        SurveyFieldRuleEffect require = new() { SurveyFieldRuleId = rule.Id, EffectType = "Require", QuestionId = seed.Question };
        SurveyFieldRuleEffect disable = new() { SurveyFieldRuleId = rule.Id, EffectType = "Disable", QuestionId = seed.Question };
        SurveyFieldRuleEffect option = new() { SurveyFieldRuleId = rule.Id, EffectType = "SetValue", QuestionId = seed.Question, ResponseId = response };
        SurveyFieldRuleEffect typed = new() { SurveyFieldRuleId = rule.Id, EffectType = "SetValue", QuestionId = seed.Question, Value = "હા " + new string('v', 400) };

        await effects.AddRangeAsync([require, disable, option, typed]);
        await effects.DeleteAsync(disable);

        (await effects.GetByRulesAsync([rule.Id])).Should().BeEquivalentTo(
            [require, option, typed], o => o.WithStrictOrdering().Excluding(e => e.Created).Excluding(e => e.LastUpdated));
        (await effects.GetByRulesAsync([])).Should().BeEmpty();
    }

    [Theory]
    [InlineData("SetValue", false, null)]
    [InlineData("SetValue", true, "x")]
    [InlineData("Require", true, null)]
    [InlineData("Disable", false, "x")]
    [InlineData("Show", false, null)]
    public async Task Effects_TheTableRefusesABrokenRow(string type, bool withResponse, string? value)
    {
        var seed = await ArrangeAsync();
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Yes', {Department}, 0, 1, 1)");
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        await seed.Rules.AddAsync(rule);
        var effects = fixture.CreateRepository<SurveyFieldRuleEffectRepository>();

        var add = () => effects.AddAsync(new SurveyFieldRuleEffect
        {
            SurveyFieldRuleId = rule.Id,
            EffectType = type,
            QuestionId = seed.Question,
            ResponseId = withResponse ? response : null,
            Value = value
        });

        (await add.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);
    }

    [Fact]
    public async Task GetByRulesAsync_ReturnsActiveRowsOfTheRules()
    {
        var seed = await ArrangeAsync();
        SurveyFieldRule rule = NewRule(seed.Survey, "a");
        SurveyFieldRule other = NewRule(seed.Survey, "b");
        await seed.Rules.AddRangeAsync([rule, other]);
        SurveyFieldRuleCondition[] conditions =
        [
            NewCondition(rule.Id, seed.Question), NewCondition(rule.Id, seed.Question), NewCondition(other.Id, seed.Question)
        ];
        SurveyFieldRuleAction[] actions =
        [
            NewAction(rule.Id, seed.Question), NewAction(rule.Id, seed.Question), NewAction(other.Id, seed.Question)
        ];
        await seed.Conditions.AddRangeAsync(conditions);
        await seed.Actions.AddRangeAsync(actions);
        await seed.Conditions.DeleteAsync(conditions[1]);
        await seed.Actions.DeleteAsync(actions[1]);

        (await seed.Conditions.GetByRulesAsync([rule.Id])).Select(c => c.Id).Should().Equal(conditions[0].Id);
        (await seed.Actions.GetByRulesAsync([rule.Id])).Select(a => a.Id).Should().Equal(actions[0].Id);
        (await seed.Conditions.GetByRulesAsync([])).Should().BeEmpty();
        (await seed.Actions.GetByRulesAsync([])).Should().BeEmpty();
    }

    private static SurveyFieldRule NewRule(int surveyId, string name)
    {
        return new SurveyFieldRule { SurveyId = surveyId, Name = name, LogicalOperatorId = 32 };
    }

    private static SurveyFieldRuleCondition NewCondition(int ruleId, int questionId)
    {
        return new SurveyFieldRuleCondition { SurveyFieldRuleId = ruleId, QuestionId = questionId, ComparisonOperatorId = 34 };
    }

    private static SurveyFieldRuleAction NewAction(int ruleId, int questionId)
    {
        return new SurveyFieldRuleAction { SurveyFieldRuleId = ruleId, ActionId = 30, QuestionId = questionId };
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 0, 0, 1, 1, 1)");
    }

    private static async Task<int> InsertAsync(string insert)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-field-rule-test"));
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(insert + "; SELECT CAST(SCOPE_IDENTITY() AS int)");
    }
}
