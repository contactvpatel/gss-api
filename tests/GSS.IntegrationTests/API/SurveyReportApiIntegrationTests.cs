using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;
using Mis = GSS.IntegrationTests.Fixtures.FakeMisService;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The Karyakar Report steps end to end on the real database. ASM permission, department scope and MIS data are faked;
/// everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyReportApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int Question, int Monthly);

    [Fact]
    public async Task KaryakarReport_GetsScheduleOwnersAndCoverage_ThenIsPublished()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";

        using var empty = await client.PostAsync($"{surveyUrl}/publish", content: null);
        empty.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await empty.Content.ReadAsStringAsync()).Should()
            .Contain("no schedule").And.Contain("primary owner").And.Contain("no coverage");
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"{surveyUrl}/questions", "questions-1", new AddSurveyQuestionsDto { QuestionIds = [seed.Question] });

        var unscheduled = await GetAsync<SurveyScheduleStepDto>(client, $"{surveyUrl}/schedule");
        unscheduled.Schedule.Should().BeNull();
        unscheduled.GeoLevels.Select(l => l.GeoLevelId).Should().Equal(Mis.RegionLevel, Mis.CenterLevel);
        SaveSurveyScheduleDto schedule = new()
        {
            GeoLevelId = Mis.CenterLevel,
            StartDate = new DateOnly(2026, 1, 31),
            EndDate = new DateOnly(2026, 12, 31),
            SurveyFrequencyTypeId = seed.Monthly,
            AllowOnDemandSurveyCreation = true
        };
        await PutAsync(client, $"{surveyUrl}/schedule", schedule);
        await PutAsync(client, $"{surveyUrl}/schedule", schedule);
        var saved = (await GetAsync<SurveyScheduleStepDto>(client, $"{surveyUrl}/schedule")).Schedule!;
        saved.StartDate.Should().Be(schedule.StartDate);
        saved.EndDate.Should().Be(schedule.EndDate);
        saved.AllowOnDemandSurveyCreation.Should().BeTrue();
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveySchedule] WHERE [SurveyId] = {survey.SurveyId}"))
            .Should().Be(1);

        await PutAsync(client, $"{surveyUrl}/owners",
            new SaveSurveyOwnersDto { PrimaryRoleId = Mis.Primary, SecondaryRoleIds = [Mis.Secondary] });
        var owners = await GetAsync<SurveyOwnersDto>(client, $"{surveyUrl}/owners");
        owners.PrimaryRoleId.Should().Be(Mis.Primary);
        owners.SecondaryRoleIds.Should().Equal(Mis.Secondary);

        var options = await OptionsAsync(client, surveyUrl, new SurveyCoverageSelectionDto());
        options.Centers.Select(c => c.Id).Should().Equal(Mis.Center, Mis.OtherCenter);
        var narrowed = await OptionsAsync(
            client, surveyUrl, new SurveyCoverageSelectionDto { RegionIds = [Mis.Region], CenterTypeIds = [Mis.CenterType] });
        narrowed.Centers.Select(c => c.Id).Should().Equal(Mis.Center);

        SurveyCoverageSelectionDto selection = new() { CenterIds = [Mis.Center] };
        (await AddCoverageAsync(client, surveyUrl, selection)).Should().Be(new SurveyCoverageAddedDto { Added = 1 });
        (await AddCoverageAsync(client, surveyUrl, selection)).Should().Be(new SurveyCoverageAddedDto { Skipped = 1 });
        var coverage = await GetAsync<SurveyCoverageDto>(client, $"{surveyUrl}/coverage");
        coverage.ScheduleGeoLevelId.Should().Be(Mis.CenterLevel);
        var row = coverage.Rows.Should().ContainSingle().Subject;
        (row.GeoLevelName, row.EntityName).Should().Be(("Center", "North Center"));

        using var moved = await client.PutAsJsonAsync($"{surveyUrl}/schedule", schedule with { GeoLevelId = Mis.RegionLevel });
        moved.StatusCode.Should().Be(HttpStatusCode.Conflict, await moved.Content.ReadAsStringAsync());

        using var published = await client.PostAsync($"{surveyUrl}/publish", content: null);
        published.StatusCode.Should().Be(HttpStatusCode.NoContent, await published.Content.ReadAsStringAsync());

        using var deleted = await client.DeleteAsync($"{surveyUrl}/coverage/{row.SurveyEntityId}");
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent, await deleted.Content.ReadAsStringAsync());
        using var deletedAgain = await client.DeleteAsync($"{surveyUrl}/coverage/{row.SurveyEntityId}");
        deletedAgain.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var progress = await GetAsync<SurveyProgressDto>(client, $"{surveyUrl}/progress");
        progress.IsActive.Should().BeTrue();
        progress.CanPublish.Should().BeFalse();

        using var unpublished = await client.PostAsync($"{surveyUrl}/unpublish", content: null);
        unpublished.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Theory]
    [InlineData("PUT", "schedule", "{}")]
    [InlineData("PUT", "owners", "{}")]
    [InlineData("PUT", "owners", """{"primaryRoleId":500,"secondaryRoleIds":null}""")]
    [InlineData("POST", "coverage", """{"regionIds":[0]}""")]
    [InlineData("POST", "coverage/options", """{"regionIds":[0]}""")]
    [InlineData("POST", "coverage/options", """{"centerTypeIds":[40,40]}""")]
    public async Task MalformedRequests_Are400(string method, string path, string body)
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        using HttpRequestMessage request = new(new HttpMethod(method), $"/api/v1/surveys/{survey.SurveyId}/{path}")
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    // A real server: it limits the request line, which the in-memory test server does not.
    [Fact]
    public async Task CoverageOptions_WithTheMostPicks_AreAnsweredByARealServer()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        host.UseKestrel(options => options.Listen(System.Net.IPAddress.Loopback, 0));
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";
        await PutAsync(client, $"{surveyUrl}/schedule", new SaveSurveyScheduleDto
        {
            GeoLevelId = Mis.CenterLevel,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            SurveyFrequencyTypeId = seed.Monthly
        });
        int[] picks = [.. Enumerable.Range(10_000, 1000)];

        var options = await OptionsAsync(client, surveyUrl, new SurveyCoverageSelectionDto { CenterIds = picks });

        options.Centers.Select(c => c.Id).Should().Equal(Mis.Center, Mis.OtherCenter);
    }

    private static async Task<SurveyCoverageOptionsDto> OptionsAsync(
        HttpClient client, string surveyUrl, SurveyCoverageSelectionDto selection)
    {
        using var response = await client.PostAsJsonAsync($"{surveyUrl}/coverage/options", selection);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GSS.Api.Models.Response<SurveyCoverageOptionsDto>>())!.Data!;
    }

    private static async Task PutAsync(HttpClient client, string url, object body)
    {
        using var response = await client.PutAsync(url, JsonContent.Create(body, body.GetType()));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    private static async Task<SurveyCoverageAddedDto> AddCoverageAsync(
        HttpClient client, string surveyUrl, SurveyCoverageSelectionDto selection)
    {
        using var response = await client.PostAsJsonAsync($"{surveyUrl}/coverage", selection);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<GSS.Api.Models.Response<SurveyCoverageAddedDto>>())!.Data!;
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
        int question = await InsertQuestionAsync("Name", questionType);
        int monthly = await InsertCodeAsync("SurveyFrequencyTypeId", "Monthly");
        await InsertCodeAsync("SurveyOwnerTypeId", "Primary");
        await InsertCodeAsync("SurveyOwnerTypeId", "Secondary");
        return new Seed(subType, assignment, anonymous, question, monthly);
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
