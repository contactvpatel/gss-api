using Dapper;
using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// <see cref="SurveyTemplateRepository"/> and <see cref="SurveyTemplateRegularExpressionRepository"/> on the real legacy
/// tables: the question bank, response options, field rule usage and the layout column.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyTemplateRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const int DepartmentA = 30;
    private const int DepartmentB = 31;

    private sealed record Seed(SurveyTemplateRepository Repository, int Survey, int OtherSurvey, int QuestionType);

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ('t', {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        int subType = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyType}, 's', 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        int survey = await InsertSurveyAsync(subType);
        int otherSurvey = await InsertSurveyAsync(subType);
        int group = await ScalarAsync<int>(@"
            INSERT INTO [dbo].[CodeGroup] ([Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('QuestionTypeId', 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        int questionType = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ('Drop Down', {group}, 1, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        return new Seed(fixture.CreateRepository<SurveyTemplateRepository>(), survey, otherSurvey, questionType);
    }

    [Fact]
    public async Task AddRangeAndUpdateRange_RoundTripNullableSectionAndLayoutRow()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync(seed, "q");
        int section = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Section] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N's', {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        SurveyTemplate template = NewTemplate(seed.Survey, question, 1);
        template.IsMandatory = true;
        template.Remarks = new string('r', 250);
        template.SectionId = section;
        template.LayoutRow = 1;

        await seed.Repository.AddRangeAsync([template]);

        var stored = (await seed.Repository.GetByIdAsync(template.Id))!;
        stored.Should().BeEquivalentTo(template, o => o.Excluding(t => t.Created).Excluding(t => t.LastUpdated));

        stored.SectionId = null;
        stored.LayoutRow = null;
        stored.Remarks = null;
        stored.QuestionOrder = 9;
        (await seed.Repository.UpdateRangeAsync([stored])).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(template.Id))!;
        updated.SectionId.Should().BeNull();
        updated.LayoutRow.Should().BeNull();
        updated.Remarks.Should().BeNull();
        updated.QuestionOrder.Should().Be(9);

        updated.LayoutRow = 4;
        (await seed.Repository.UpdateAsync(updated)).Should().BeTrue();
        (await seed.Repository.GetByIdAsync(template.Id))!.LayoutRow.Should().Be(4);
    }

    [Fact]
    public async Task UpdateSettingsAsync_WritesOnlyTheSettings()
    {
        var (seed, stored, changed) = await ArrangeChangedCopyAsync();

        (await seed.Repository.UpdateSettingsAsync(changed)).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(stored.Id))!;
        updated.IsMandatory.Should().BeTrue();
        updated.Remarks.Should().Be("changed");
        updated.QuestionOrder.Should().Be(1, "the layout owns it");
        updated.SectionId.Should().BeNull("the layout owns it");
        updated.LayoutRow.Should().BeNull("the layout owns it");
        updated.IsConditional.Should().BeFalse("field rules own it");
    }

    [Fact]
    public async Task UpdateLayoutAsync_WritesOnlyThePlacement()
    {
        var (seed, stored, changed) = await ArrangeChangedCopyAsync();

        (await seed.Repository.UpdateLayoutAsync([changed])).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(stored.Id))!;
        updated.QuestionOrder.Should().Be(5);
        updated.SectionId.Should().Be(changed.SectionId);
        updated.LayoutRow.Should().Be(3);
        updated.IsMandatory.Should().BeFalse("the settings own it");
        updated.Remarks.Should().Be("stored", "the settings own it");
        updated.IsConditional.Should().BeFalse("field rules own it");
    }

    [Fact]
    public async Task UpdateOrderAsync_WritesOnlyTheOrder()
    {
        var (seed, stored, changed) = await ArrangeChangedCopyAsync();

        (await seed.Repository.UpdateOrderAsync([changed])).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(stored.Id))!;
        updated.Should().BeEquivalentTo(stored, o => o
            .Excluding(t => t.QuestionOrder).Excluding(t => t.Created).Excluding(t => t.LastUpdated));
        updated.QuestionOrder.Should().Be(5);
    }

    [Fact]
    public async Task UpdateLayoutAsync_WithADeletedQuestion_WritesNothing()
    {
        var (seed, stored, changed) = await ArrangeChangedCopyAsync();
        SurveyTemplate deleted = NewTemplate(seed.Survey, stored.QuestionId, 2);
        await seed.Repository.AddAsync(deleted);
        await seed.Repository.DeleteAsync(deleted);

        (await seed.Repository.UpdateLayoutAsync([changed, deleted])).Should().BeFalse();

        (await seed.Repository.GetByIdAsync(stored.Id))!.QuestionOrder.Should().Be(1);
    }

    [Fact]
    public async Task GetBySurveyAsync_OrdersAndSkipsDeletedAndOtherSurveys()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync(seed, "q");
        SurveyTemplate second = NewTemplate(seed.Survey, question, 2);
        SurveyTemplate first = NewTemplate(seed.Survey, question, 1);
        SurveyTemplate tied = NewTemplate(seed.Survey, question, 2);
        SurveyTemplate deleted = NewTemplate(seed.Survey, question, 0);
        SurveyTemplate other = NewTemplate(seed.OtherSurvey, question, 1);
        foreach (var template in new[] { second, first, tied, deleted, other })
        {
            await seed.Repository.AddAsync(template);
        }

        await seed.Repository.DeleteAsync(deleted);

        var templates = await seed.Repository.GetBySurveyAsync(seed.Survey);

        templates.Select(t => t.Id).Should().Equal(first.Id, second.Id, tied.Id);
    }

    [Fact]
    public async Task BelongsToSurveyAsync_CountsDeleted_NotOtherSurveys()
    {
        var seed = await ArrangeAsync();
        SurveyTemplate template = NewTemplate(seed.Survey, await InsertQuestionAsync(seed, "q"), 1);
        await seed.Repository.AddAsync(template);
        await seed.Repository.DeleteAsync(template);

        (await seed.Repository.BelongsToSurveyAsync(template.Id, seed.Survey)).Should().BeTrue();
        (await seed.Repository.BelongsToSurveyAsync(template.Id, seed.OtherSurvey)).Should().BeFalse();
        (await seed.Repository.BelongsToSurveyAsync(999999, seed.Survey)).Should().BeFalse();
    }

    [Fact]
    public async Task GetAvailableQuestionsAsync_ExcludesUsedDeletedAndOtherDepartments_AndOffersRemovedOnesAgain()
    {
        var seed = await ArrangeAsync();
        int used = await InsertQuestionAsync(seed, "used");
        int removed = await InsertQuestionAsync(seed, "b removed");
        int free = await InsertQuestionAsync(seed, "a free");
        int usedElsewhere = await InsertQuestionAsync(seed, "c elsewhere");
        await InsertQuestionAsync(seed, "deleted", isDeleted: true);
        await InsertQuestionAsync(seed, "other department", departmentId: DepartmentB);
        await seed.Repository.AddAsync(NewTemplate(seed.Survey, used, 1));
        SurveyTemplate gone = NewTemplate(seed.Survey, removed, 2);
        await seed.Repository.AddAsync(gone);
        await seed.Repository.DeleteAsync(gone);
        await seed.Repository.AddAsync(NewTemplate(seed.OtherSurvey, usedElsewhere, 1));

        var available = await seed.Repository.GetAvailableQuestionsAsync(seed.Survey, DepartmentA);

        available.Select(q => q.QuestionId).Should().Equal(free, removed, usedElsewhere);
        available[0].Name.Should().Be("a free");
        available[0].QuestionTypeId.Should().Be(seed.QuestionType);
        available[0].QuestionTypeName.Should().Be("Drop Down");
        available[0].DepartmentId.Should().Be(DepartmentA);
        available[0].IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task GetQuestionInfosAsync_IncludesDeletedQuestions_AndUnknownTypes()
    {
        var seed = await ArrangeAsync();
        int deleted = await InsertQuestionAsync(seed, "deleted", isDeleted: true);
        int untyped = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'પ્રશ્ન', 999999, {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");

        var infos = await seed.Repository.GetQuestionInfosAsync([deleted, untyped, 999999]);

        infos.Should().HaveCount(2);
        infos.Single(i => i.QuestionId == deleted).IsDeleted.Should().BeTrue();
        infos.Single(i => i.QuestionId == untyped).QuestionTypeName.Should().BeEmpty();
        infos.Single(i => i.QuestionId == untyped).Name.Should().Be("પ્રશ્ન");
        (await seed.Repository.GetQuestionInfosAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task GetQuestionOptionsAsync_SkipsDeletedLinksAndResponses()
    {
        var seed = await ArrangeAsync();
        List<int> questions = [];
        for (int i = 0; i < 12; i++)
        {
            questions.Add(await InsertQuestionAsync(seed, $"q{i}"));
        }

        int yes = await InsertResponseAsync("Yes");
        int no = await InsertResponseAsync("No");
        int deletedResponse = await InsertResponseAsync("Gone", isDeleted: true);
        int unlinked = await InsertResponseAsync("Unlinked");
        await InsertOptionAsync(questions[11], no, 2);
        await InsertOptionAsync(questions[11], yes, 1);
        await InsertOptionAsync(questions[11], deletedResponse, 3);
        await InsertOptionAsync(questions[11], unlinked, 4, isDeleted: true);
        await InsertOptionAsync(questions[0], yes, 1);

        var options = await seed.Repository.GetQuestionOptionsAsync(questions);

        options.Select(o => (o.QuestionId, o.ResponseId, o.Name, o.DisplayOrder)).Should().Equal(
            (questions[0], yes, "Yes", 1), (questions[11], yes, "Yes", 1), (questions[11], no, "No", 2));
        (await seed.Repository.GetQuestionOptionsAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task QuestionInfosAndOptions_CarryTheStoredTranslations()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync(seed, "Attended?");
        int yes = await InsertResponseAsync("Yes");
        await InsertOptionAsync(question, yes, 1);
        await ScalarAsync<int>($@"
            UPDATE [dbo].[Question] SET [LanguageMetadata] = N'{{""gu"":{{""Name"":""હાજર?""}}}}' WHERE [QuestionId] = {question};
            UPDATE [dbo].[Response] SET [LanguageMetadata] = N'{{""gu"":{{""Name"":""હા""}}}}' WHERE [ResponseId] = {yes};
            SELECT 1");

        var info = (await seed.Repository.GetQuestionInfosAsync([question])).Single();
        var option = (await seed.Repository.GetQuestionOptionsAsync([question])).Single();

        info.LanguageMetadata.Should().Be("{\"gu\":{\"Name\":\"હાજર?\"}}");
        option.LanguageMetadata.Should().Be("{\"gu\":{\"Name\":\"હા\"}}");
    }

    [Fact]
    public async Task FindRuleNamesUsingQuestionAsync_ConditionOrAction_IgnoresDeletedRows()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync(seed, "q");
        int source = await InsertRuleAsync(seed.Survey, "b source");
        await InsertConditionAsync(source, question);
        int target = await InsertRuleAsync(seed.Survey, "a target");
        await InsertActionAsync(target, question);
        int deletedRule = await InsertRuleAsync(seed.Survey, "deleted rule", isDeleted: true);
        await InsertConditionAsync(deletedRule, question);
        int deletedChild = await InsertRuleAsync(seed.Survey, "deleted child");
        await InsertConditionAsync(deletedChild, question, isDeleted: true);
        await InsertActionAsync(deletedChild, question, isDeleted: true);
        int otherSurvey = await InsertRuleAsync(seed.OtherSurvey, "other survey");
        await InsertConditionAsync(otherSurvey, question);

        (await seed.Repository.FindRuleNamesUsingQuestionAsync(seed.Survey, question)).Should().Equal("a target", "b source");
        (await seed.Repository.FindRuleNamesUsingQuestionAsync(seed.Survey, 999999)).Should().BeEmpty();
    }

    [Fact]
    public async Task RegularExpressionLinks_StoreUnicodeMessages()
    {
        var seed = await ArrangeAsync();
        var repository = fixture.CreateRepository<SurveyTemplateRegularExpressionRepository>();
        int question = await InsertQuestionAsync(seed, "q");
        SurveyTemplate template = NewTemplate(seed.Survey, question, 1);
        SurveyTemplate other = NewTemplate(seed.Survey, question, 2);
        await seed.Repository.AddAsync(template);
        await seed.Repository.AddAsync(other);
        int expression = await ScalarAsync<int>(@"
            INSERT INTO [dbo].[RegularExpression] ([Name], [Pattern], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'digits', N'^[0-9]+$', N'Digits only', 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        SurveyTemplateRegularExpression kept = new()
        {
            SurveyTemplateId = template.Id,
            RegularExpressionId = expression,
            ValidationMessage = "ફક્ત અંકો"
        };
        SurveyTemplateRegularExpression removed = new()
        {
            SurveyTemplateId = other.Id,
            RegularExpressionId = expression,
            ValidationMessage = "gone"
        };
        await repository.AddRangeAsync([kept, removed]);
        await repository.DeleteAsync(removed);

        var links = await repository.GetByTemplatesAsync([template.Id, other.Id]);

        links.Should().ContainSingle().Which.ValidationMessage.Should().Be("ફક્ત અંકો");
        links[0].SurveyTemplateRegularExpressionId.Should().Be(kept.Id);
        links[0].ValidationMessage = "અંક";
        (await repository.UpdateAsync(links[0])).Should().BeTrue();
        (await repository.GetByTemplatesAsync([template.Id]))[0].ValidationMessage.Should().Be("અંક");
        (await repository.GetByTemplatesAsync([])).Should().BeEmpty();
    }

    /// <summary>A stored question, and a copy of it with every settable value changed.</summary>
    private async Task<(Seed Seed, SurveyTemplate Stored, SurveyTemplate Changed)> ArrangeChangedCopyAsync()
    {
        var seed = await ArrangeAsync();
        SurveyTemplate stored = NewTemplate(seed.Survey, await InsertQuestionAsync(seed, "q"), 1);
        stored.Remarks = "stored";
        await seed.Repository.AddAsync(stored);
        var changed = (await seed.Repository.GetByIdAsync(stored.Id))!;
        changed.IsMandatory = true;
        changed.IsConditional = true;
        changed.Remarks = "changed";
        changed.QuestionOrder = 5;
        changed.SectionId = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Section] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N's', {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        changed.LayoutRow = 3;
        return (seed, stored, changed);
    }

    private static SurveyTemplate NewTemplate(int surveyId, int questionId, int order)
    {
        return new SurveyTemplate { SurveyId = surveyId, QuestionId = questionId, QuestionOrder = order };
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {DepartmentA}, 1, 0, 0, 1, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertQuestionAsync(Seed seed, string name, bool isDeleted = false, int departmentId = DepartmentA)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'{name}', {seed.QuestionType}, {departmentId}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertResponseAsync(string name, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'{name}', {DepartmentA}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertOptionAsync(int questionId, int responseId, int displayOrder, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[QuestionResponse] ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({questionId}, {responseId}, {displayOrder}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertRuleAsync(int surveyId, string name, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyFieldRule] ([SurveyId], [Name], [LogicalOperatorId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyId}, '{name}', 1, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertConditionAsync(int ruleId, int questionId, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyFieldRuleCondition]
                ([SurveyFieldRuleId], [QuestionId], [ComparisonOperatorId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({ruleId}, {questionId}, 1, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertActionAsync(int ruleId, int questionId, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyFieldRuleAction] ([SurveyFieldRuleId], [ActionId], [QuestionId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({ruleId}, 1, {questionId}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static async Task<T> ScalarAsync<T>(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-survey-template-test"));
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql) ?? throw new InvalidOperationException("No value returned.");
    }
}
