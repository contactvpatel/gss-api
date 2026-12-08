using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Services.Interfaces;
using GSS.Core.Helpers;
using GSS.Core.Models;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Exporting a survey's responses end to end on the real database: the direct download and the background export.
/// ASM permission, department scope and MIS are faked (<see cref="FakeMisService"/> names persons 7001 and 7002).
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyResponseExportsApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int TextBox);

    [Fact]
    public async Task Export_Csv_IsOneRowPerResponse_NamedFromMis()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int first = await InsertResponseAsync(surveyId, createdBy: 7001);
        await InsertResponseAsync(surveyId, createdBy: 7002, personId: 7001);
        await InsertAnswerAsync(first, seed.TextBox, "More seating");

        using var response = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses/export?format=csv");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Content.Headers.ContentType!.MediaType.Should().Be("text/csv");
        response.Content.Headers.ContentDisposition!.FileNameStar.Should().MatchRegex(@"^Pulse survey-1 - responses - \d{4}-\d{2}-\d{2}\.csv$");
        response.Headers.CacheControl!.NoStore.Should().BeTrue();
        string csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync()).TrimStart('﻿');
        csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().Equal(
            "#,Submitted (UTC),Last changed (UTC),Name,For,Entity,Comments",
            "1,2026-12-01 09:00:00,2026-12-01 09:00:00,Atma Swami,,,More seating",
            "2,2026-12-01 09:00:00,2026-12-01 09:00:00,Bhakti Swami,Atma Swami,,");
        csv.Should().NotContain("7001").And.NotContain("7002");
    }

    [Fact]
    public async Task Export_Xlsx_IsAWorkbook()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        await InsertResponseAsync(surveyId, createdBy: 7001);

        using var response = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses/export?format=xlsx");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.Should().Be(ExportFormats.ContentType(ExportFormats.Xlsx));
        (await response.Content.ReadAsByteArrayAsync()).Take(2).Should().Equal((byte)'P', (byte)'K');
    }

    [Theory]
    [InlineData("")]
    [InlineData("?format=pdf")]
    [InlineData("?format=CSV")]
    public async Task Export_BadFormat_Is400(string query)
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);

        using var response = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses/export{query}");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Export_MissingSurvey_Is404()
    {
        await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);

        using var response = await client.GetAsync("/api/v1/surveys/999999/responses/export?format=csv");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task BackgroundExport_IsQueued_Built_AndDownloaded()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int first = await InsertResponseAsync(surveyId, createdBy: 7001);
        await InsertAnswerAsync(first, seed.TextBox, "More seating");

        var queued = await QueueAsync(client, surveyId, ExportFormats.Csv, "export-1");
        var again = await QueueAsync(client, surveyId, ExportFormats.Csv, "export-2");
        queued.Status.Should().Be(SurveyResponseExportStatus.Queued);
        again.ExportId.Should().Be(queued.ExportId, "a pending export of the same format is returned");
        using (var notReady = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses/exports/{queued.ExportId}/file"))
        {
            notReady.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        await using (var scope = host.Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<ISurveyResponseExportService>().RunDueAsync()).Should().Be(1);
        }

        var list = await GetAsync<SurveyExportsDto>(client, $"/api/v1/surveys/{surveyId}/responses/exports");
        list.ResponseCount.Should().Be(1);
        list.DownloadNowLimit.Should().Be(ISurveyResponseExportService.DownloadNowLimit);
        var ready = list.Exports.Single();
        (ready.ExportId, ready.Status, ready.ResponseCount).Should().Be((queued.ExportId, SurveyResponseExportStatus.Ready, 1));

        using var file = await client.GetAsync($"/api/v1/surveys/{surveyId}/responses/exports/{queued.ExportId}/file");
        file.StatusCode.Should().Be(HttpStatusCode.OK);
        file.Content.Headers.ContentDisposition!.FileNameStar.Should().Be(ready.FileName);
        Encoding.UTF8.GetString(await file.Content.ReadAsByteArrayAsync()).Should().Contain("Atma Swami,,,More seating");
    }

    [Fact]
    public async Task BackgroundExport_FileOfAnotherSurvey_Is404()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        int otherSurvey = await CreateSurveyAsync(client, seed, "survey-2");
        var queued = await QueueAsync(client, surveyId, ExportFormats.Xlsx, "export-1");
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ISurveyResponseExportService>().RunDueAsync();
        }

        using var response = await client.GetAsync($"/api/v1/surveys/{otherSurvey}/responses/exports/{queued.ExportId}/file");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task BackgroundExport_BadFormat_Is400()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        int surveyId = await CreateSurveyAsync(client, seed);
        using HttpRequestMessage request = new(HttpMethod.Post, $"/api/v1/surveys/{surveyId}/responses/exports")
        {
            Content = JsonContent.Create(new CreateSurveyExportDto { Format = "pdf" })
        };
        request.Headers.Add(IdempotencyLimits.HeaderName, "export-bad");

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<SurveyExportDto> QueueAsync(HttpClient client, int surveyId, string format, string key)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, $"/api/v1/surveys/{surveyId}/responses/exports")
        {
            Content = JsonContent.Create(new CreateSurveyExportDto { Format = format })
        };
        request.Headers.Add(IdempotencyLimits.HeaderName, key);
        using var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<SurveyExportDto>>())!.Data!;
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
