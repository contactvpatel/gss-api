using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using FluentAssertions.Equivalency;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;
using Mis = GSS.IntegrationTests.Fixtures.FakeMisService;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The survey list's Clone and Assign actions end to end on the real database. ASM permission, department scope and MIS
/// data are faked; everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyCloneAssignApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int FirstQuestion, int SecondQuestion, int Monthly);

    [Fact]
    public async Task KaryakarReport_IsPreviewedThenAssigned()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";
        await SetUpStepsAsync(client, surveyUrl, seed);
        SurveyAssignmentRequestDto request = new() { Periods = ["2026-01", "2026-02"] };

        using var unpublished = await client.GetAsync($"{surveyUrl}/assignment/periods");
        unpublished.StatusCode.Should().Be(HttpStatusCode.Conflict, await unpublished.Content.ReadAsStringAsync());
        using var published = await client.PostAsync($"{surveyUrl}/publish", content: null);
        published.StatusCode.Should().Be(HttpStatusCode.NoContent, await published.Content.ReadAsStringAsync());

        var periods = await GetAsync<IReadOnlyList<SurveyAssignmentPeriodDto>>(client, $"{surveyUrl}/assignment/periods");
        periods.Select(p => p.Period).Should().Equal("2026-01", "2026-02", "2026-03");
        periods.SelectMany(p => p.AssignedDates).Should().BeEmpty();

        var preview = await AssignmentAsync(client, $"{surveyUrl}/assignment/preview", request);
        (preview.CoveredEntityCount, preview.AssignableEntityCount, preview.NewAssignmentCount, preview.NewOwnerCount, preview.NewOccurrenceCount)
            .Should().Be((2, 1, 1, 1, 2));
        preview.Entities.Select(e => (e.Name, e.PrimaryPositionCount)).Should().Equal(("North Center", 1), ("South Center", 0));
        (await CountAsync("SurveyAssignment", survey.SurveyId)).Should().Be(0);

        var assigned = await AssignmentAsync(client, $"{surveyUrl}/assignment", request);
        (assigned.NewAssignmentCount, assigned.NewOwnerCount, assigned.NewOccurrenceCount).Should().Be((1, 1, 2));
        (await CountAsync("SurveyAssignment", survey.SurveyId)).Should().Be(1);
        (await ScalarAsync<int>(Joined("SurveyAssignmentOwner", survey.SurveyId))).Should().Be(1);
        (await ScalarAsync<int>(Joined("SurveyOccurrence", survey.SurveyId))).Should().Be(2);
        (await ScalarAsync<int>(Joined("SurveyOccurrence", survey.SurveyId)
            + " AND c.[SurveyDueDate] = DATEADD(day, 5, c.[SurveyEndDate]) AND c.[SurveySubmittedDate] IS NULL")).Should().Be(2);

        var again = await AssignmentAsync(client, $"{surveyUrl}/assignment", request);
        (again.NewAssignmentCount, again.NewOwnerCount, again.NewOccurrenceCount, again.ExistingOccurrenceCount)
            .Should().Be((0, 0, 0, 2));
        (await ScalarAsync<int>(Joined("SurveyOccurrence", survey.SurveyId))).Should().Be(2);
        var marked = await GetAsync<IReadOnlyList<SurveyAssignmentPeriodDto>>(client, $"{surveyUrl}/assignment/periods");
        marked.SelectMany(p => p.AssignedDates).Should().Equal(new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28));

        using var empty = await client.PostAsJsonAsync($"{surveyUrl}/assignment", new SurveyAssignmentRequestDto());
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest, await empty.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Survey_IsClonedWithItsSteps()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string sourceUrl = $"/api/v1/surveys/{survey.SurveyId}";
        await SetUpStepsAsync(client, sourceUrl, seed);
        await AddSideBySideRuleAndValidationAsync(survey.SurveyId, seed);
        using var published = await client.PostAsync($"{sourceUrl}/publish", content: null);
        published.StatusCode.Should().Be(HttpStatusCode.NoContent, await published.Content.ReadAsStringAsync());
        await AssignmentAsync(client, $"{sourceUrl}/assignment", new SurveyAssignmentRequestDto { Periods = ["2026-01"] });
        CloneSurveyDto request = new() { Name = "Clone - Monthly report" };

        var clone = await PostAsync<SurveyDto>(client, $"{sourceUrl}/clone", "clone-1", request);

        clone.SurveyId.Should().NotBe(survey.SurveyId);
        (clone.Name, clone.IsActive).Should().Be((request.Name, false));
        string cloneUrl = $"/api/v1/surveys/{clone.SurveyId}";

        var questions = await GetAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"{cloneUrl}/questions");
        questions.Select(q => q.Row).Should().Equal(1, 1);
        questions.SelectMany(q => q.Validations).Should().ContainSingle();
        questions.Should().BeEquivalentTo(
            await GetAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"{sourceUrl}/questions"),
            o => o.WithStrictOrdering().Excluding((IMemberInfo m) => m.Name == "SurveyTemplateId" || m.Name == "SurveyTemplateRegularExpressionId"));
        var rules = await GetAsync<IReadOnlyList<SurveyFieldRuleDto>>(client, $"{cloneUrl}/rules");
        rules.Should().ContainSingle().Which.Conditions.Should().ContainSingle();
        rules.Should().BeEquivalentTo(
            await GetAsync<IReadOnlyList<SurveyFieldRuleDto>>(client, $"{sourceUrl}/rules"),
            o => o.Excluding((IMemberInfo m) => m.Name == "SurveyFieldRuleId" || m.Name == "SurveyFieldRuleConditionId" || m.Name == "SurveyFieldRuleActionId"));
        (await GetAsync<SurveyScheduleStepDto>(client, $"{cloneUrl}/schedule")).Schedule.Should().BeEquivalentTo(
            (await GetAsync<SurveyScheduleStepDto>(client, $"{sourceUrl}/schedule")).Schedule,
            o => o.Excluding(s => s!.SurveyScheduleId));
        (await GetAsync<SurveyOwnersDto>(client, $"{cloneUrl}/owners")).Should().BeEquivalentTo(
            await GetAsync<SurveyOwnersDto>(client, $"{sourceUrl}/owners"));
        (await GetAsync<SurveyCoverageDto>(client, $"{cloneUrl}/coverage")).Should().BeEquivalentTo(
            await GetAsync<SurveyCoverageDto>(client, $"{sourceUrl}/coverage"),
            o => o.Excluding((IMemberInfo m) => m.Name == "SurveyEntityId"));
        (await CountAsync("SurveyAssignment", clone.SurveyId)).Should().Be(0);

        var replayed = await PostAsync<SurveyDto>(client, $"{sourceUrl}/clone", "clone-1", request);
        replayed.SurveyId.Should().Be(clone.SurveyId);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[Survey]")).Should().Be(2);

        await PutAsync(client, $"{cloneUrl}/owners",
            new SaveSurveyOwnersDto { PrimaryRoleId = Mis.Secondary, SecondaryRoleIds = [Mis.Primary] });
        (await GetAsync<SurveyOwnersDto>(client, $"{sourceUrl}/owners")).PrimaryRoleId.Should().Be(Mis.Primary);
    }

    private static async Task SetUpStepsAsync(HttpClient client, string surveyUrl, Seed seed)
    {
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client,
            $"{surveyUrl}/questions",
            "questions-1",
            new AddSurveyQuestionsDto { QuestionIds = [seed.FirstQuestion, seed.SecondQuestion] });
        await PutAsync(client, $"{surveyUrl}/schedule", new SaveSurveyScheduleDto
        {
            GeoLevelId = Mis.CenterLevel,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 3, 31),
            SurveyFrequencyTypeId = seed.Monthly
        });
        await PutAsync(client, $"{surveyUrl}/owners",
            new SaveSurveyOwnersDto { PrimaryRoleId = Mis.Primary, SecondaryRoleIds = [Mis.Secondary] });
        using var coverage = await client.PostAsJsonAsync($"{surveyUrl}/coverage", new SurveyCoverageSelectionDto());
        coverage.StatusCode.Should().Be(HttpStatusCode.OK, await coverage.Content.ReadAsStringAsync());
    }

    // Written directly: the point is that they are copied, not how their own endpoints build them.
    private static async Task AddSideBySideRuleAndValidationAsync(int surveyId, Seed seed)
    {
        await ScalarAsync<int>(
            $"UPDATE [dbo].[SurveyTemplate] SET [LayoutRow] = 1 WHERE [SurveyId] = {surveyId}; SELECT @@ROWCOUNT");
        int expression = await InsertAsync(
            "INSERT INTO [dbo].[RegularExpression] ([Name], [Pattern], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('digits', '[0-9]+', N'Digits only', 0, 1, 1)");
        await InsertAsync($@"
            INSERT INTO [dbo].[SurveyTemplateRegularExpression]
                ([SurveyTemplateId], [RegularExpressionId], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            SELECT [SurveyTemplateId], {expression}, N'Numbers', 0, 1, 1 FROM [dbo].[SurveyTemplate]
            WHERE [SurveyId] = {surveyId} AND [QuestionId] = {seed.FirstQuestion}");
        int rule = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyFieldRule] ([SurveyId], [Name], [LogicalOperatorId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyId}, 'Show', 1, 0, 1, 1)");
        await InsertAsync(
            $"INSERT INTO [dbo].[SurveyFieldRuleCondition] ([SurveyFieldRuleId], [QuestionId], [ComparisonOperatorId], [ResponseValue], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({rule}, {seed.FirstQuestion}, 2, 'yes', 0, 1, 1)");
        await InsertAsync(
            $"INSERT INTO [dbo].[SurveyFieldRuleAction] ([SurveyFieldRuleId], [ActionId], [QuestionId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({rule}, 3, {seed.SecondQuestion}, 0, 1, 1)");
    }

    private static async Task<SurveyAssignmentSummaryDto> AssignmentAsync(
        HttpClient client, string url, SurveyAssignmentRequestDto request)
    {
        using var response = await client.PostAsJsonAsync(url, request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<SurveyAssignmentSummaryDto>>())!.Data!;
    }

    private static Task<int> CountAsync(string table, int surveyId)
    {
        return ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[{table}] WHERE [SurveyId] = {surveyId}");
    }

    private static string Joined(string table, int surveyId)
    {
        return $@"SELECT COUNT(*) FROM [dbo].[{table}] c
            JOIN [dbo].[SurveyAssignment] a ON a.[SurveyAssignmentId] = c.[SurveyAssignmentId]
            WHERE a.[SurveyId] = {surveyId}";
    }

    private static async Task PutAsync(HttpClient client, string url, object body)
    {
        using var response = await client.PutAsync(url, JsonContent.Create(body, body.GetType()));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    private async Task<Seed> ArrangeAsync()
    {
        await ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Karyakar Report");
        int anonymous = await InsertCodeAsync("SurveyAnonymousTypeId", "No");
        int questionType = await InsertCodeAsync("QuestionTypeId", "Text Box");
        int first = await InsertQuestionAsync("Name", questionType);
        int second = await InsertQuestionAsync("Age", questionType);
        int monthly = await InsertCodeAsync("SurveyFrequencyTypeId", "Monthly");
        await InsertCodeAsync("SurveyOwnerTypeId", "Primary");
        await InsertCodeAsync("SurveyOwnerTypeId", "Secondary");
        return new Seed(subType, assignment, anonymous, first, second, monthly);
    }

    private HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static Task<SurveyDto> CreateSurveyAsync(HttpClient client, Seed seed)
    {
        return PostAsync<SurveyDto>(client, "/api/v1/surveys", "report-1", new CreateSurveyDto
        {
            Name = "Monthly report",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = seed.SubType,
            SurveyAssignmentTypeId = seed.Assignment,
            SurveyAnonymousTypeId = seed.Anonymous
        });
    }
}
