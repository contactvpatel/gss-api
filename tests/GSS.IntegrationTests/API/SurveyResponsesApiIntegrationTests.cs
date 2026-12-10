using System.Net;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Browsing a survey's responses end to end on the real database. ASM permission, department scope and MIS are faked
/// (<see cref="FakeMisService"/> names persons 7001 and 7002); everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyResponsesApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int TextBox);

    [Fact]
    public async Task List_ReturnsPage()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int first = await InsertResponseAsync(surveyId, createdBy: 7001);
        int second = await InsertResponseAsync(surveyId, createdBy: 7002, personId: 7001);
        await InsertResponseAsync(surveyId, createdBy: 7001);

        var page = await GetAsync<SurveyResponsePageDto>(client, $"/api/v1/surveys/{surveyId}/responses?page=1&pageSize=2");

        page.Total.Should().Be(3);
        page.HasMore.Should().BeTrue();
        page.Items.Select(i => (i.SurveyResponseId, i.Number, i.Name, i.SubjectName))
            .Should().Equal((first, 1, "Atma Swami", null), (second, 2, "Bhakti Swami", "Atma Swami"));
    }

    [Theory]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=0")]
    public async Task List_BadPaging_Is400(string query)
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);

        using var response = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses?{query}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Get_ReturnsResponseWithNeighbours()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int first = await InsertResponseAsync(surveyId, createdBy: 7001);
        int second = await InsertResponseAsync(surveyId, createdBy: 7002);
        await InsertAnswerAsync(second, seed.TextBox, "More seating");

        var detail = await GetAsync<SurveyResponseDetailDto>(client, $"/api/v1/surveys/{surveyId}/responses/{second}");

        detail.Number.Should().Be(2);
        detail.Total.Should().Be(2);
        detail.PreviousId.Should().Be(first);
        detail.NextId.Should().BeNull();
        detail.Name.Should().Be("Bhakti Swami");
        detail.Answers.Should().Equal(new SurveyLaunchAnswerDto { QuestionId = seed.TextBox, Value = "More seating" });
    }

    [Fact]
    public async Task Get_ResponseOfAnotherSurvey_Is404()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int otherSurvey = await CreateSurveyAsync(client, seed, "survey-2");
        int other = await InsertResponseAsync(otherSurvey, createdBy: 7001);

        using var response = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses/{other}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_NeverReturnsIdsOfPeople()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int response = await InsertResponseAsync(surveyId, createdBy: 7001, personId: 7002);

        string list = await client.GetStringAsync($"/api/v1/surveys/{surveyId}/responses");
        string detail = await client.GetStringAsync($"/api/v1/surveys/{surveyId}/responses/{response}");

        foreach (string json in new[] { list, detail })
        {
            foreach (string name in new[] { "createdBy", "lastUpdatedBy", "personId", "positionId", "roleId", "personEntityId", "eventId", "surveyOccurrenceId" })
            {
                json.Should().NotContainEquivalentOf($"\"{name}\"");
            }

            json.Should().NotContain("7001").And.NotContain("7002");
        }
    }

    private async Task<Seed> ArrangeAsync()
    {
        await ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Event");
        int anonymous = await InsertCodeAsync("SurveyAnonymousTypeId", "No");
        int textBoxType = await InsertCodeAsync("QuestionTypeId", "Text Box");
        int textBox = await InsertQuestionAsync("Comments", textBoxType);
        return new Seed(subType, assignment, anonymous, textBox);
    }

    private static async Task<int> CreateSurveyAsync(HttpClient client, Seed seed, string key = "survey-1")
    {
        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", key, new CreateSurveyDto
        {
            Name = "Pulse " + key,
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = seed.SubType,
            SurveyAssignmentTypeId = seed.Assignment,
            SurveyAnonymousTypeId = seed.Anonymous
        });
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"/api/v1/surveys/{survey.SurveyId}/questions", "questions-" + key,
            new AddSurveyQuestionsDto { QuestionIds = [seed.TextBox] });
        return survey.SurveyId;
    }

    private static Task<int> InsertResponseAsync(int surveyId, int createdBy, int? personId = null)
    {
        string person = personId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponse] ([SurveyId], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy], [PersonId])
            VALUES ({surveyId}, 0, '2026-12-01T09:00:00', {createdBy}, '2026-12-01T09:00:00', {createdBy}, {person})");
    }

    private static Task<int> InsertAnswerAsync(int responseId, int questionId, string value)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponseAnswer] ([SurveyResponseId], [QuestionId], [ResponseId], [Value], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({responseId}, {questionId}, NULL, N'{value}', 0, 1, 1)");
    }

    private HttpClient CreateClient(WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }
}
