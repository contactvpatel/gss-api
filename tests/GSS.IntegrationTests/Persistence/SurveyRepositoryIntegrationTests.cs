using Dapper;
using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// <see cref="SurveyRepository"/> on the real legacy <c>dbo.Survey</c> table: joined names, department scoping, lookup
/// codes and the per-survey update lock.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const int DepartmentA = 30;
    private const int DepartmentB = 31;

    private sealed record Seed(SurveyRepository Repository, int TypeA, int SubTypeA, int SubTypeB, int AssignmentCode);

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int typeA = await InsertSurveyTypeAsync("Type A", DepartmentA);
        int typeB = await InsertSurveyTypeAsync("Type B", DepartmentB);
        int subTypeA = await InsertSubTypeAsync(typeA, "Sub A");
        int subTypeB = await InsertSubTypeAsync(typeB, "Sub B");
        int group = await InsertCodeGroupAsync("SurveyAssignmentTypeId");
        int code = await InsertCodeAsync(group, "Event", 1);
        return new Seed(fixture.CreateRepository<SurveyRepository>(), typeA, subTypeA, subTypeB, code);
    }

    [Fact]
    public async Task AddAndUpdate_RoundTrip()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "ચાતુર્માસ નિયમ", DepartmentA);
        survey.IsActive = true;
        survey.EnableMultiLanguage = true;
        survey.PrimaryLanguageId = 65;
        survey.LanguageMetadata = """{"gu":{"Name":"નિયમ"}}""";
        survey.AllowDeletedQuestionResponseInDataDump = true;
        survey.ShowSectionsAsSteps = true;
        survey.ShowQuestionsSideBySide = true;

        await seed.Repository.AddAsync(survey);

        survey.SurveyId.Should().BePositive();
        var stored = (await seed.Repository.GetByIdAsync(survey.SurveyId))!;
        stored.Should().BeEquivalentTo(survey, o => o.Excluding(s => s.Created).Excluding(s => s.LastUpdated));

        stored.Name = "Renamed";
        stored.AllowDeletedQuestionResponseInDataDump = false;
        stored.ShowSectionsAsSteps = false;
        stored.ShowQuestionsSideBySide = false;
        (await seed.Repository.UpdateAsync(stored)).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(survey.SurveyId))!;
        updated.Name.Should().Be("Renamed");
        updated.AllowDeletedQuestionResponseInDataDump.Should().BeFalse();
        updated.ShowSectionsAsSteps.Should().BeFalse();
        updated.ShowQuestionsSideBySide.Should().BeFalse();
    }

    [Fact]
    public async Task SurveyInsertedWithoutTheLayoutColumn_ShowsEverySectionAtOnce()
    {
        var seed = await ArrangeAsync();

        // The legacy app and old pods during a rolling deploy insert without the column.
        int id = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [SurveyAnonymousTypeId],
                 [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'Legacy', N'd', {seed.SubTypeA}, {DepartmentA}, {seed.AssignmentCode}, 62, 0, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");

        var legacy = (await seed.Repository.GetByIdAsync(id))!;
        legacy.ShowSectionsAsSteps.Should().BeFalse();
        legacy.ShowQuestionsSideBySide.Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Update_KeepsPublishAndLanguageColumnsAnotherWriterChanged(bool batch)
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Draft", DepartmentA);
        await seed.Repository.AddAsync(survey);
        var stale = (await seed.Repository.GetByIdAsync(survey.Id))!;
        await ScalarAsync<int>($$$"""
            UPDATE [dbo].[Survey]
            SET [IsActive] = 1, [EnableMultiLanguage] = 1, [PrimaryLanguageId] = 65, [LanguageMetadata] = N'{"gu":{"Name":"n"}}'
            WHERE [SurveyId] = {{{survey.Id}}};
            SELECT @@ROWCOUNT
            """);

        stale.Name = "Renamed";
        bool written = batch
            ? await seed.Repository.UpdateRangeAsync([stale])
            : await seed.Repository.UpdateAsync(stale);

        written.Should().BeTrue();
        var updated = (await seed.Repository.GetByIdAsync(survey.Id))!;
        updated.Name.Should().Be("Renamed");
        updated.IsActive.Should().BeTrue("publishing owns it");
        updated.EnableMultiLanguage.Should().BeTrue("the languages step owns it");
        updated.PrimaryLanguageId.Should().Be(65);
        updated.LanguageMetadata.Should().Be("""{"gu":{"Name":"n"}}""");
    }

    [Fact]
    public async Task UpdateLanguagesAsync_WritesOnlyTheLanguageColumns()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Draft", DepartmentA);
        await seed.Repository.AddAsync(survey);
        var changed = (await seed.Repository.GetByIdAsync(survey.Id))!;
        changed.Name = "stale";
        changed.IsActive = true;
        changed.EnableMultiLanguage = true;
        changed.PrimaryLanguageId = 65;
        changed.LanguageMetadata = """{"gu":{"Name":"નિયમ","Description":"નોંધ"}}""";

        (await seed.Repository.UpdateLanguagesAsync(changed)).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(survey.Id))!;
        updated.EnableMultiLanguage.Should().BeTrue();
        updated.PrimaryLanguageId.Should().Be(65);
        updated.LanguageMetadata.Should().Be(changed.LanguageMetadata);
        updated.Name.Should().Be("Draft");
        updated.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task GetStepCountsAsync_CountsActiveRows_AndOnlyPrimaryOwners()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Report", DepartmentA);
        Survey other = NewSurvey(seed, "Other", DepartmentA);
        await seed.Repository.AddRangeAsync([survey, other]);
        int ownerTypes = await InsertCodeGroupAsync("SurveyOwnerTypeId");
        int primary = await InsertCodeAsync(ownerTypes, "Primary", 1);
        int secondary = await InsertCodeAsync(ownerTypes, "Secondary", 2);
        foreach ((int surveyId, int type, int deleted) in new[]
        {
            (survey.Id, primary, 0), (survey.Id, primary, 1), (survey.Id, secondary, 0), (other.Id, primary, 0)
        })
        {
            await ScalarAsync<int>($@"
                INSERT INTO [dbo].[SurveyOwner] ([SurveyId], [SurveyOwnerTypeId], [RoleId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
                VALUES ({surveyId}, {type}, 1, {deleted}, 1, 1);
                SELECT CAST(SCOPE_IDENTITY() AS int)");
        }

        foreach ((int surveyId, int deleted) in new[] { (survey.Id, 0), (survey.Id, 0), (survey.Id, 1), (other.Id, 0) })
        {
            await ScalarAsync<int>($@"
                INSERT INTO [dbo].[SurveySchedule]
                    ([SurveyId], [GeoLevelId], [StartDate], [EndDate], [SurveyFrequencyTypeId], [AllowOnDemandSurveyCreation], [IsDeleted], [CreatedBy], [LastUpdatedBy])
                VALUES ({surveyId}, 1, '2026-01-01', '2026-02-01', 1, 0, {deleted}, 1, 1);
                SELECT CAST(SCOPE_IDENTITY() AS int)");
            await ScalarAsync<int>($@"
                INSERT INTO [dbo].[SurveyEntity] ([SurveyId], [GeoLevelId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
                VALUES ({surveyId}, 1, {deleted}, 1, 1);
                SELECT CAST(SCOPE_IDENTITY() AS int)");
        }

        var counts = await seed.Repository.GetStepCountsAsync(survey.Id);

        counts.Should().BeEquivalentTo(new { Schedules = 2, PrimaryOwners = 1, CoverageRows = 2 });
        (await seed.Repository.GetStepCountsAsync(999999)).Should().BeEquivalentTo(
            new { Schedules = 0, PrimaryOwners = 0, CoverageRows = 0 });
    }

    [Fact]
    public async Task UpdateActiveAsync_WritesOnlyIsActive()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Draft", DepartmentA);
        await seed.Repository.AddAsync(survey);
        var changed = (await seed.Repository.GetByIdAsync(survey.Id))!;
        changed.Name = "stale";
        changed.EnableMultiLanguage = true;
        changed.IsActive = true;

        (await seed.Repository.UpdateActiveAsync(changed)).Should().BeTrue();

        var updated = (await seed.Repository.GetByIdAsync(survey.Id))!;
        updated.IsActive.Should().BeTrue();
        updated.Name.Should().Be("Draft");
        updated.EnableMultiLanguage.Should().BeFalse();
    }

    [Fact]
    public async Task GetByDepartmentsAsync_ReturnsActiveSurveysByName_WithJoinedNames()
    {
        var seed = await ArrangeAsync();
        Survey second = NewSurvey(seed, "Beta", DepartmentA);
        Survey first = NewSurvey(seed, "Alpha", DepartmentA);
        Survey deleted = NewSurvey(seed, "Gone", DepartmentA);
        Survey other = NewSurvey(seed, "Other", DepartmentB, seed.SubTypeB);
        await seed.Repository.AddRangeAsync([second, first, deleted, other]);
        await seed.Repository.DeleteAsync(deleted);

        var surveys = await seed.Repository.GetByDepartmentsAsync([DepartmentA]);

        surveys.Select(s => s.Name).Should().Equal("Alpha", "Beta");
        surveys[0].SurveySubTypeName.Should().Be("Sub A");
        surveys[0].SurveyTypeId.Should().Be(seed.TypeA);
        surveys[0].AssignmentTypeName.Should().Be("Event");
        (await seed.Repository.GetByDepartmentsAsync([DepartmentA, DepartmentB])).Should().HaveCount(3);
        (await seed.Repository.GetByDepartmentsAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task GetDetailAsync_FillsSurveyTypeId_AndIsNullWhenDeleted()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Alpha", DepartmentA);
        await seed.Repository.AddAsync(survey);

        var detail = await seed.Repository.GetDetailAsync(survey.Id);

        detail!.SurveyTypeId.Should().Be(seed.TypeA);
        detail.SurveySubTypeName.Should().Be("Sub A");
        await seed.Repository.DeleteAsync(survey);
        (await seed.Repository.GetDetailAsync(survey.Id)).Should().BeNull();
    }

    [Fact]
    public async Task IsInDepartmentsAsync_CountsDeletedSurveys()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Alpha", DepartmentA);
        await seed.Repository.AddAsync(survey);
        await seed.Repository.DeleteAsync(survey);

        (await seed.Repository.IsInDepartmentsAsync(survey.Id, [DepartmentA])).Should().BeTrue("deleting twice stays a success");
        (await seed.Repository.IsInDepartmentsAsync(survey.Id, [DepartmentB])).Should().BeFalse();
        (await seed.Repository.IsInDepartmentsAsync(survey.Id, [])).Should().BeFalse();
    }

    [Fact]
    public async Task GetCodesAsync_SkipsDeletedCodes_AndOtherGroups()
    {
        var seed = await ArrangeAsync();
        int anonymous = await InsertCodeGroupAsync("SurveyAnonymousTypeId");
        int unrelated = await InsertCodeGroupAsync("QuestionTypeId");
        await InsertCodeAsync(anonymous, "No", 2);
        await InsertCodeAsync(anonymous, "Yes", 1);
        await InsertCodeAsync(anonymous, "Gone", 3, isDeleted: true);
        await InsertCodeAsync(unrelated, "Text Box", 1);

        var codes = await seed.Repository.GetCodesAsync();

        codes.Select(c => (c.GroupName, c.Name)).Should().Equal(
            ("SurveyAnonymousTypeId", "Yes"), ("SurveyAnonymousTypeId", "No"), ("SurveyAssignmentTypeId", "Event"));
        codes[0].CodeId.Should().BePositive();
        codes[0].DisplayOrder.Should().Be(1);
    }

    [Fact]
    public async Task FindActiveSubTypeOwnersAsync_NeedsActiveSubTypeAndType()
    {
        var seed = await ArrangeAsync();
        int deletedType = await InsertSurveyTypeAsync("Deleted", DepartmentA, isDeleted: true);
        int orphan = await InsertSubTypeAsync(deletedType, "Orphan");
        int deletedSubType = await InsertSubTypeAsync(seed.TypeA, "Deleted", isDeleted: true);

        var owners = await seed.Repository.FindActiveSubTypeOwnersAsync(
            [seed.SubTypeA, seed.SubTypeB, orphan, deletedSubType, 999]);

        owners.Select(o => (o.SurveySubTypeId, o.DepartmentId))
            .Should().BeEquivalentTo([(seed.SubTypeA, DepartmentA), (seed.SubTypeB, DepartmentB)]);
        (await seed.Repository.FindActiveSubTypeOwnersAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task FindIdsWithActiveQuestionsAsync_IgnoresDeletedTemplates()
    {
        var seed = await ArrangeAsync();
        Survey used = NewSurvey(seed, "Used", DepartmentA);
        Survey emptied = NewSurvey(seed, "Emptied", DepartmentA);
        await seed.Repository.AddRangeAsync([used, emptied]);
        int question = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'q', 1, {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        await InsertTemplateAsync(used.Id, question, isDeleted: false);
        await InsertTemplateAsync(used.Id, question, isDeleted: false);
        await InsertTemplateAsync(emptied.Id, question, isDeleted: true);

        (await seed.Repository.FindIdsWithActiveQuestionsAsync([used.Id, emptied.Id])).Should().Equal(used.Id);
        (await seed.Repository.FindIdsWithActiveQuestionsAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task FindIdsWithCoverageAsync_IgnoresDeletedRows()
    {
        var seed = await ArrangeAsync();
        Survey covered = NewSurvey(seed, "Covered", DepartmentA);
        Survey cleared = NewSurvey(seed, "Cleared", DepartmentA);
        await seed.Repository.AddRangeAsync([covered, cleared]);
        await ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyEntity] ([SurveyId], [GeoLevelId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({covered.Id}, 1, 0, 1, 1), ({covered.Id}, 2, 0, 1, 1), ({cleared.Id}, 1, 1, 1, 1);
            SELECT 1");

        (await seed.Repository.FindIdsWithCoverageAsync([covered.Id, cleared.Id])).Should().Equal(covered.Id);
        (await seed.Repository.FindIdsWithCoverageAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task QuestionSurveyUsages_NameEachLiveSurveyOnce_ByName()
    {
        var seed = await ArrangeAsync();
        Survey second = NewSurvey(seed, "Beta", DepartmentB);
        Survey first = NewSurvey(seed, "Alpha", DepartmentA);
        first.IsActive = true;
        Survey removed = NewSurvey(seed, "Removed", DepartmentA);
        Survey emptied = NewSurvey(seed, "Emptied", DepartmentA);
        await seed.Repository.AddRangeAsync([second, first, removed, emptied]);
        int question = await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'used', 1, {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
        await InsertTemplateAsync(second.Id, question, isDeleted: false);
        await InsertTemplateAsync(first.Id, question, isDeleted: false);
        await InsertTemplateAsync(first.Id, question, isDeleted: false);
        await InsertTemplateAsync(removed.Id, question, isDeleted: false);
        await InsertTemplateAsync(emptied.Id, question, isDeleted: true);
        await seed.Repository.DeleteAsync(removed);
        var questions = fixture.CreateRepository<QuestionRepository>();

        var usages = await questions.GetSurveyUsagesAsync([question]);

        usages.Select(u => (u.UsedId, u.SurveyId, u.SurveyName, u.DepartmentId, u.IsActive)).Should().Equal(
            (question, first.Id, "Alpha", DepartmentA, true),
            (question, second.Id, "Beta", DepartmentB, false));
        (await questions.GetSurveyUsagesAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task Activity_ReportsAssignmentsAndCollectedAnswers_OfLiveRowsOnly()
    {
        var seed = await ArrangeAsync();
        Survey assigned = NewSurvey(seed, "Assigned", DepartmentA);
        Survey answered = NewSurvey(seed, "Answered", DepartmentA);
        Survey both = NewSurvey(seed, "Both", DepartmentA);
        Survey cleared = NewSurvey(seed, "Cleared", DepartmentA);
        Survey untouched = NewSurvey(seed, "Untouched", DepartmentA);
        await seed.Repository.AddRangeAsync([assigned, answered, both, cleared, untouched]);
        await InsertAssignmentAsync(assigned.Id, isDeleted: false);
        await InsertSubmissionAsync(answered.Id, isDeleted: false);
        await InsertAssignmentAsync(both.Id, isDeleted: false);
        await InsertAssignmentAsync(both.Id, isDeleted: false);
        await InsertSubmissionAsync(both.Id, isDeleted: false);
        await InsertAssignmentAsync(cleared.Id, isDeleted: true);
        await InsertSubmissionAsync(cleared.Id, isDeleted: true);

        var activity = await seed.Repository.GetActivityAsync(
            [assigned.Id, answered.Id, both.Id, cleared.Id, untouched.Id]);

        activity.Select(a => (a.SurveyId, a.IsAssigned, a.IsAnswered)).Should().BeEquivalentTo(
        [
            (assigned.Id, true, false),
            (answered.Id, false, true),
            (both.Id, true, true)
        ]);
        (await seed.Repository.GetActivityAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task SurveyTypeAndSubTypeUsages_CoverLiveSurveys()
    {
        var seed = await ArrangeAsync();
        Survey beta = NewSurvey(seed, "Beta", DepartmentA);
        beta.IsActive = true;
        Survey alpha = NewSurvey(seed, "Alpha", DepartmentB);
        Survey elsewhere = NewSurvey(seed, "Elsewhere", DepartmentB, seed.SubTypeB);
        Survey removed = NewSurvey(seed, "Removed", DepartmentA);
        await seed.Repository.AddRangeAsync([beta, alpha, elsewhere, removed]);
        await seed.Repository.DeleteAsync(removed);
        var types = fixture.CreateRepository<SurveyTypeRepository>();
        var subTypes = fixture.CreateRepository<SurveySubTypeRepository>();

        var byType = await types.GetSurveyUsagesAsync([seed.TypeA]);
        var bySubType = await subTypes.GetSurveyUsagesAsync([seed.SubTypeA]);

        byType.Select(u => (u.UsedId, u.SurveyId, u.SurveyName, u.DepartmentId, u.IsActive)).Should().Equal(
            (seed.TypeA, alpha.Id, "Alpha", DepartmentB, false),
            (seed.TypeA, beta.Id, "Beta", DepartmentA, true));
        bySubType.Select(u => (u.UsedId, u.SurveyId)).Should().Equal((seed.SubTypeA, alpha.Id), (seed.SubTypeA, beta.Id));
        (await types.GetSurveyUsagesAsync([])).Should().BeEmpty();
        (await subTypes.GetSurveyUsagesAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task SectionAndRegularExpressionUsages_CoverQuestionsOnLiveSurveysOnly()
    {
        var seed = await ArrangeAsync();
        Survey asking = NewSurvey(seed, "Asking", DepartmentA);
        asking.IsActive = true;
        Survey dropped = NewSurvey(seed, "Dropped", DepartmentA);
        Survey removed = NewSurvey(seed, "Removed", DepartmentA);
        await seed.Repository.AddRangeAsync([asking, dropped, removed]);
        int question = await InsertQuestionAsync("asked", DepartmentA);
        int section = await InsertSectionAsync("Basics");
        int expression = await InsertRegularExpressionAsync("Digits");

        // Held twice by one survey.
        int first = await InsertTemplateAsync(asking.Id, question, isDeleted: false);
        int second = await InsertTemplateAsync(asking.Id, question, isDeleted: false);
        int gone = await InsertTemplateAsync(dropped.Id, question, isDeleted: true);
        int onRemoved = await InsertTemplateAsync(removed.Id, question, isDeleted: false);
        foreach (int template in new[] { first, second, gone, onRemoved })
        {
            await PlaceInSectionAsync(template, section);
            await InsertValidationAsync(template, expression, isDeleted: false);
        }

        // A validation taken off a question that stays.
        int unvalidated = await InsertTemplateAsync(dropped.Id, question, isDeleted: false);
        await InsertValidationAsync(unvalidated, expression, isDeleted: true);
        await seed.Repository.DeleteAsync(removed);
        var sections = fixture.CreateRepository<SectionRepository>();
        var expressions = fixture.CreateRepository<RegularExpressionRepository>();

        var bySection = await sections.GetSurveyUsagesAsync([section]);
        var byExpression = await expressions.GetSurveyUsagesAsync([expression]);

        bySection.Select(u => (u.UsedId, u.SurveyId, u.SurveyName, u.DepartmentId, u.IsActive)).Should().Equal(
            (section, asking.Id, "Asking", DepartmentA, true));
        byExpression.Select(u => (u.UsedId, u.SurveyId, u.SurveyName, u.DepartmentId, u.IsActive)).Should().Equal(
            (expression, asking.Id, "Asking", DepartmentA, true));
        (await sections.GetSurveyUsagesAsync([])).Should().BeEmpty();
        (await expressions.GetSurveyUsagesAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteGuards_CountOnlyQuestionsOnLiveSurveys()
    {
        var seed = await ArrangeAsync();
        Survey live = NewSurvey(seed, "Live", DepartmentA);
        Survey gone = NewSurvey(seed, "Gone", DepartmentA);
        await seed.Repository.AddRangeAsync([live, gone]);
        int onLive = await InsertQuestionAsync("on live", DepartmentA);
        int onGone = await InsertQuestionAsync("on gone", DepartmentA);
        int takenOff = await InsertQuestionAsync("taken off", DepartmentA);
        int liveSection = await InsertSectionAsync("Live section");
        int goneSection = await InsertSectionAsync("Gone section");
        int liveExpression = await InsertRegularExpressionAsync("Live digits");
        int goneExpression = await InsertRegularExpressionAsync("Gone digits");
        int takenOffExpression = await InsertRegularExpressionAsync("Taken off digits");

        int onLiveTemplate = await InsertTemplateAsync(live.Id, onLive, isDeleted: false);
        await PlaceInSectionAsync(onLiveTemplate, liveSection);
        await InsertValidationAsync(onLiveTemplate, liveExpression, isDeleted: false);

        // Deleting a survey leaves its rows active: they hold nothing any more.
        int onGoneTemplate = await InsertTemplateAsync(gone.Id, onGone, isDeleted: false);
        await PlaceInSectionAsync(onGoneTemplate, goneSection);
        await InsertValidationAsync(onGoneTemplate, goneExpression, isDeleted: false);
        await seed.Repository.DeleteAsync(gone);

        // A validation row left active on a question taken off a live survey.
        int takenOffTemplate = await InsertTemplateAsync(live.Id, takenOff, isDeleted: true);
        await InsertValidationAsync(takenOffTemplate, takenOffExpression, isDeleted: false);

        var questions = fixture.CreateRepository<QuestionRepository>();
        var sections = fixture.CreateRepository<SectionRepository>();
        var expressions = fixture.CreateRepository<RegularExpressionRepository>();

        (await questions.FindIdsWithActiveSurveyTemplatesAsync([onLive, onGone, takenOff])).Should().Equal(onLive);
        (await sections.FindIdsWithActiveSurveyTemplatesAsync([liveSection, goneSection])).Should().Equal(liveSection);
        (await expressions.FindIdsInUseAsync([liveExpression, goneExpression, takenOffExpression])).Should().Equal(liveExpression);
    }

    [Fact]
    public async Task QuestionLock_FindsOnlyAnActiveQuestion()
    {
        await ArrangeAsync();
        int active = await InsertQuestionAsync("active", DepartmentA);
        int deleted = await InsertQuestionAsync("deleted", DepartmentA);
        await ScalarAsync<int>($"UPDATE [dbo].[Question] SET [IsDeleted] = 1 WHERE [QuestionId] = {deleted}; SELECT @@ROWCOUNT");
        var questions = fixture.CreateRepository<QuestionRepository>();

        (await questions.LockAsync(active)).Should().BeTrue();
        (await questions.LockAsync(deleted)).Should().BeFalse();
        (await questions.LockAsync(int.MaxValue)).Should().BeFalse();
    }

    [Fact]
    public async Task ResponseSurveyUsages_CoverOfferedResponses_AndOnesWithCollectedAnswers()
    {
        var seed = await ArrangeAsync();
        Survey offering = NewSurvey(seed, "Offering", DepartmentA);
        offering.IsActive = true;
        Survey answered = NewSurvey(seed, "Answered", DepartmentB);
        Survey untouched = NewSurvey(seed, "Untouched", DepartmentA);
        Survey removed = NewSurvey(seed, "Removed", DepartmentA);
        await seed.Repository.AddRangeAsync([offering, answered, untouched, removed]);
        int offered = await InsertQuestionAsync("offered", DepartmentA);
        int dropped = await InsertQuestionAsync("dropped", DepartmentA);
        int yes = await InsertResponseAsync("Yes", DepartmentA);
        int unused = await InsertResponseAsync("Unused", DepartmentA);

        // Offered now, on a survey that holds the question twice.
        await InsertQuestionResponseAsync(offered, yes, isDeleted: false);
        await InsertTemplateAsync(offering.Id, offered, isDeleted: false);
        await InsertTemplateAsync(offering.Id, offered, isDeleted: false);
        await InsertTemplateAsync(removed.Id, offered, isDeleted: false);
        await InsertAnswerAsync(removed.Id, offered, yes);

        // Taken off the question and the question off the survey, after answers came in.
        await InsertQuestionResponseAsync(dropped, yes, isDeleted: true);
        await InsertTemplateAsync(answered.Id, dropped, isDeleted: true);
        await InsertAnswerAsync(answered.Id, dropped, yes);

        // Taken off with nothing collected, or with only a deleted answer.
        await InsertTemplateAsync(untouched.Id, dropped, isDeleted: false);
        await InsertAnswerAsync(untouched.Id, dropped, yes, isDeleted: true);
        await InsertQuestionResponseAsync(offered, unused, isDeleted: true);
        await seed.Repository.DeleteAsync(removed);
        var responses = fixture.CreateRepository<ResponseRepository>();

        var usages = await responses.GetSurveyUsagesAsync([yes]);

        usages.Select(u => (u.UsedId, u.SurveyId, u.SurveyName, u.DepartmentId, u.IsActive)).Should().Equal(
            (yes, answered.Id, "Answered", DepartmentB, false),
            (yes, offering.Id, "Offering", DepartmentA, true));
        (await responses.GetSurveyUsagesAsync([unused])).Should().BeEmpty("no collected answer can hold it");
        (await responses.GetSurveyUsagesAsync([])).Should().BeEmpty();
    }

    [Fact]
    public async Task QuestionSurveyUsages_CoverSurveysTheQuestionIsOn_AndOnesWithCollectedAnswers()
    {
        var seed = await ArrangeAsync();
        Survey asking = NewSurvey(seed, "Asking", DepartmentA);
        asking.IsActive = true;
        Survey answered = NewSurvey(seed, "Answered", DepartmentB);
        Survey dropped = NewSurvey(seed, "Dropped", DepartmentA);
        Survey withdrawn = NewSurvey(seed, "Withdrawn", DepartmentA);
        Survey removed = NewSurvey(seed, "Removed", DepartmentA);
        await seed.Repository.AddRangeAsync([asking, answered, dropped, withdrawn, removed]);
        int question = await InsertQuestionAsync("asked", DepartmentA);
        int other = await InsertQuestionAsync("other", DepartmentA);
        int yes = await InsertResponseAsync("Yes", DepartmentA);
        await InsertTemplateAsync(asking.Id, question, isDeleted: false);
        await InsertTemplateAsync(asking.Id, question, isDeleted: false);
        await InsertTemplateAsync(answered.Id, question, isDeleted: true);
        await InsertAnswerAsync(answered.Id, question, yes);
        await InsertTemplateAsync(dropped.Id, question, isDeleted: true);
        await InsertAnswerAsync(dropped.Id, other, yes);
        await InsertTemplateAsync(withdrawn.Id, question, isDeleted: true);
        await InsertAnswerAsync(withdrawn.Id, question, yes, isDeleted: true);
        await InsertTemplateAsync(removed.Id, question, isDeleted: false);
        await seed.Repository.DeleteAsync(removed);
        var questions = fixture.CreateRepository<QuestionRepository>();

        var usages = await questions.GetSurveyUsagesAsync([question]);

        usages.Select(u => (u.UsedId, u.SurveyId, u.SurveyName, u.DepartmentId, u.IsActive)).Should().Equal(
            (question, answered.Id, "Answered", DepartmentB, false),
            (question, asking.Id, "Asking", DepartmentA, true));
        (await questions.GetSurveyUsagesAsync([other])).Should().BeEmpty("it is on no survey");
    }

    [Fact]
    public async Task LockAsync_SecondTransactionWaits()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Alpha", DepartmentA);
        await seed.Repository.AddAsync(survey);
        await using var first = fixture.CreateTransactionManager();
        await using var second = fixture.CreateTransactionManager();
        var firstRepository = fixture.CreateRepository<SurveyRepository>(first);
        var secondRepository = fixture.CreateRepository<SurveyRepository>(second);
        await first.BeginTransactionAsync();
        await second.BeginTransactionAsync();
        (await firstRepository.LockAsync(survey.Id)).Should().BeTrue();

        var waiting = secondRepository.LockAsync(survey.Id);
        await Task.Delay(TimeSpan.FromMilliseconds(500));

        waiting.IsCompleted.Should().BeFalse("the first transaction holds the survey");
        await first.CommitAsync();
        (await waiting.WaitAsync(TimeSpan.FromSeconds(10))).Should().BeTrue();
        await second.CommitAsync();
    }

    [Fact]
    public async Task LockAsync_DeletedOrUnknownSurvey_IsFalse()
    {
        var seed = await ArrangeAsync();
        Survey survey = NewSurvey(seed, "Alpha", DepartmentA);
        await seed.Repository.AddAsync(survey);
        await seed.Repository.DeleteAsync(survey);

        (await seed.Repository.LockAsync(survey.Id)).Should().BeFalse();
        (await seed.Repository.LockAsync(999999)).Should().BeFalse();
    }

    private static Survey NewSurvey(Seed seed, string name, int departmentId, int? subTypeId = null)
    {
        return new Survey
        {
            Name = name,
            Description = "d",
            DepartmentId = departmentId,
            SurveySubTypeId = subTypeId ?? seed.SubTypeA,
            SurveyAssignmentTypeId = seed.AssignmentCode,
            SurveyAnonymousTypeId = 62
        };
    }

    private static Task<int> InsertSurveyTypeAsync(string name, int departmentId, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyType] ([Name], [Description], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ('{name}', 'd', {departmentId}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertSubTypeAsync(int surveyTypeId, string name, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [Description], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyTypeId}, '{name}', 'd', {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertCodeGroupAsync(string name)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[CodeGroup] ([Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('{name}', 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertCodeAsync(int codeGroupId, string name, int displayOrder, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ('{name}', {codeGroupId}, {displayOrder}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertQuestionAsync(string name, int departmentId)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'{name}', 1, {departmentId}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertResponseAsync(string name, int departmentId)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'{name}', {departmentId}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertQuestionResponseAsync(int questionId, int responseId, bool isDeleted)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[QuestionResponse] ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({questionId}, {responseId}, 1, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    /// <summary>One collected submission of the survey with one answer.</summary>
    private static Task<int> InsertAnswerAsync(int surveyId, int questionId, int responseId, bool isDeleted = false)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyResponse] ([SurveyId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyId}, 0, 1, 1);
            INSERT INTO [dbo].[SurveyResponseAnswer] ([SurveyResponseId], [QuestionId], [ResponseId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (CAST(SCOPE_IDENTITY() AS int), {questionId}, {responseId}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertTemplateAsync(int surveyId, int questionId, bool isDeleted)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyTemplate]
                ([SurveyId], [QuestionId], [IsMandatory], [IsConditional], [QuestionOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyId}, {questionId}, 0, 0, 1, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertAssignmentAsync(int surveyId, bool isDeleted)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyAssignment]
                ([SurveyId], [GeoLevelId], [EntityId], [SurveyOwnerTypeId], [PositionId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyId}, 1, 1, 1, 1, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertSubmissionAsync(int surveyId, bool isDeleted)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyResponse] ([SurveyId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyId}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertSectionAsync(string name)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[Section] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES (N'{name}', {DepartmentA}, 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> InsertRegularExpressionAsync(string name)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[RegularExpression] ([Name], [Pattern], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ('{name}', 'x', N'm', 0, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static Task<int> PlaceInSectionAsync(int surveyTemplateId, int sectionId)
    {
        return ScalarAsync<int>($@"
            UPDATE [dbo].[SurveyTemplate] SET [SectionId] = {sectionId} WHERE [SurveyTemplateId] = {surveyTemplateId};
            SELECT @@ROWCOUNT");
    }

    private static Task<int> InsertValidationAsync(int surveyTemplateId, int regularExpressionId, bool isDeleted)
    {
        return ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyTemplateRegularExpression]
                ([SurveyTemplateId], [RegularExpressionId], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({surveyTemplateId}, {regularExpressionId}, N'm', {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private static async Task<T> ScalarAsync<T>(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-survey-test"));
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql) ?? throw new InvalidOperationException("No value returned.");
    }
}
