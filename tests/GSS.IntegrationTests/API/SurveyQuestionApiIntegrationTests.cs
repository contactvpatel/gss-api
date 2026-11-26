using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The survey builder end to end on the real database: create a survey, pick questions, put two side by side. ASM
/// permission and department scope are faked (<see cref="SurveyApi"/>); everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyQuestionApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    [Fact]
    public async Task ArrangeTwoQuestions_PairThem_ReadsBackOneRow()
    {
        await ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Event");
        int anonymous = await InsertCodeAsync("SurveyAnonymousTypeId", "No");
        int questionType = await InsertCodeAsync("QuestionTypeId", "Text Box");
        int first = await InsertQuestionAsync("Name", questionType);
        int second = await InsertQuestionAsync("BAPS ID", questionType);
        using var host = CreateHost(Factory);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;

        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", "survey-1", new CreateSurveyDto
        {
            Name = "Pulse",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = subType,
            SurveyAssignmentTypeId = assignment,
            SurveyAnonymousTypeId = anonymous
        });
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";
        var bank = await GetAsync<IReadOnlyList<AvailableQuestionDto>>(client, $"{surveyUrl}/available-questions");
        bank.Select(q => q.QuestionId).Should().Equal(second, first);

        var added = await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"{surveyUrl}/questions", "questions-1", new AddSurveyQuestionsDto { QuestionIds = [first, second] });
        added.Select(q => (q.QuestionId, q.Row)).Should().Equal((first, 1), (second, 2));

        using var layout = await client.PutAsJsonAsync($"{surveyUrl}/layout", new SurveyLayoutDto
        {
            Rows = [new SurveyLayoutRowDto { SurveyTemplateIds = [.. added.Select(q => q.SurveyTemplateId)] }]
        });
        layout.StatusCode.Should().Be(HttpStatusCode.NoContent, await layout.Content.ReadAsStringAsync());

        var questions = await GetAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"{surveyUrl}/questions");
        questions.Select(q => (q.QuestionId, q.Name, q.Row)).Should().Equal((first, "Name", 1), (second, "BAPS ID", 1));
        (await GetAsync<IReadOnlyList<AvailableQuestionDto>>(client, $"{surveyUrl}/available-questions")).Should().BeEmpty();

        using var stale = await client.PutAsJsonAsync($"{surveyUrl}/layout", new SurveyLayoutDto
        {
            Rows = [new SurveyLayoutRowDto { SurveyTemplateIds = [added[0].SurveyTemplateId] }]
        });
        stale.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var removed = await client.DeleteAsync($"{surveyUrl}/questions/{added[0].SurveyTemplateId}");
        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"{surveyUrl}/questions"))
            .Should().ContainSingle().Which.Row.Should().Be(1);

        using var nullRow = await client.PutAsync($"{surveyUrl}/layout",
            new StringContent("""{"rows":[null]}""", System.Text.Encoding.UTF8, "application/json"));
        nullRow.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var nullIds = await client.PutAsync($"{surveyUrl}/layout",
            new StringContent("""{"rows":[{"surveyTemplateIds":null}]}""", System.Text.Encoding.UTF8, "application/json"));
        nullIds.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
