using System.Net;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The response summary end to end on the real database. ASM permission and department scope are faked; everything
/// else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyResultsApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int DropDown, int TextBox, int Yes, int No);

    [Fact]
    public async Task Summary_CountsAnswers()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyWithQuestionsAsync(client, seed);
        int first = await InsertResponseAsync(surveyId, "2026-12-01T09:00:00");
        int second = await InsertResponseAsync(surveyId, "2026-12-02T10:30:00");
        await InsertAnswerAsync(first, seed.DropDown, seed.Yes, null);
        await InsertAnswerAsync(second, seed.DropDown, seed.Yes, null);
        await InsertAnswerAsync(first, seed.TextBox, null, "Very well organised");
        await InsertAnswerAsync(second, seed.TextBox, null, "More seating");

        var summary = await GetAsync<SurveyResultsSummaryDto>(client, $"/api/v1/surveys/{surveyId}/results/summary");

        summary.SurveyId.Should().Be(surveyId);
        summary.ResponseCount.Should().Be(2);
        summary.LastResponseAt.Should().Be(new DateTime(2026, 12, 2, 10, 30, 0, DateTimeKind.Utc));
        var dropDown = summary.Questions.Single(q => q.QuestionId == seed.DropDown);
        dropDown.Kind.Should().Be(SurveyResultKinds.Choice);
        dropDown.AnsweredCount.Should().Be(2);
        dropDown.Options.Select(o => (o.Name, o.Count, o.Offered)).Should().Equal(("Yes", 2, true), ("No", 0, true));
        var textBox = summary.Questions.Single(q => q.QuestionId == seed.TextBox);
        textBox.Kind.Should().Be(SurveyResultKinds.Text);
        textBox.Latest.Should().Equal("More seating", "Very well organised");
    }

    [Fact]
    public async Task Summary_WithoutResponses_IsZero()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyWithQuestionsAsync(client, seed);

        var summary = await GetAsync<SurveyResultsSummaryDto>(client, $"/api/v1/surveys/{surveyId}/results/summary");

        summary.ResponseCount.Should().Be(0);
        summary.LastResponseAt.Should().BeNull();
        summary.Questions.Select(q => (q.QuestionId, q.AnsweredCount)).Should().Equal((seed.DropDown, 0), (seed.TextBox, 0));
    }

    [Fact]
    public async Task Summary_UnknownSurvey_Is404()
    {
        await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);

        using var response = await client.GetAsync("/api/v1/surveys/999999/results/summary");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Summary_SameData_Is304()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyWithQuestionsAsync(client, seed);
        string url = $"/api/v1/surveys/{surveyId}/results/summary";
        using var first = await client.GetAsync(url);
        first.Headers.ETag.Should().NotBeNull();

        using HttpRequestMessage again = new(HttpMethod.Get, url);
        again.Headers.IfNoneMatch.Add(first.Headers.ETag!);
        using var second = await client.SendAsync(again);

        second.StatusCode.Should().Be(HttpStatusCode.NotModified);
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
        int dropDownType = await InsertCodeAsync("QuestionTypeId", "Drop Down");
        int textBoxType = await InsertCodeAsync("QuestionTypeId", "Text Box");
        int dropDown = await InsertQuestionAsync("Attending", dropDownType);
        int textBox = await InsertQuestionAsync("Comments", textBoxType);
        int yes = await InsertOptionAsync(dropDown, "Yes", 1);
        int no = await InsertOptionAsync(dropDown, "No", 2);
        return new Seed(subType, assignment, anonymous, dropDown, textBox, yes, no);
    }

    private static async Task<int> InsertOptionAsync(int questionId, string name, int displayOrder)
    {
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'{name}', {Department}, 0, 1, 1)");
        await InsertAsync(
            $"INSERT INTO [dbo].[QuestionResponse] ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({questionId}, {response}, {displayOrder}, 0, 1, 1)");
        return response;
    }

    private static async Task<int> CreateSurveyWithQuestionsAsync(HttpClient client, Seed seed)
    {
        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", "survey-1", new CreateSurveyDto
        {
            Name = "Pulse",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = seed.SubType,
            SurveyAssignmentTypeId = seed.Assignment,
            SurveyAnonymousTypeId = seed.Anonymous
        });
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"/api/v1/surveys/{survey.SurveyId}/questions", "questions-1",
            new AddSurveyQuestionsDto { QuestionIds = [seed.DropDown, seed.TextBox] });
        return survey.SurveyId;
    }

    private static Task<int> InsertResponseAsync(int surveyId, string lastUpdated)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponse] ([SurveyId], [IsDeleted], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES ({surveyId}, 0, 1, '{lastUpdated}', 1)");
    }

    private static Task<int> InsertAnswerAsync(int responseId, int questionId, int? optionId, string? value)
    {
        string option = optionId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        string text = value is null ? "NULL" : $"N'{value}'";
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponseAnswer] ([SurveyResponseId], [QuestionId], [ResponseId], [Value], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({responseId}, {questionId}, {option}, {text}, 0, 1, 1)");
    }

    private HttpClient CreateClient(WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }
}
