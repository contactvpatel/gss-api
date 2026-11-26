using System.Net;
using System.Net.Http.Json;
using Dapper;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Core.Helpers;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The survey builder end to end on the real database: create a survey, pick questions, put two side by side. ASM
/// permission and department scope are faked (they need MIS and ASM); everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyQuestionApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const int Department = 30;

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
        using var host = CreateHost();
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

    private WebApplicationFactory<GSS.Api.Program> CreateHost()
    {
        return Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var handler = services.Single(d => d.ImplementationType == typeof(AsmPermissionHandler));
            services.Remove(handler);
            services.AddSingleton<IAuthorizationHandler, AllowAsmPermissions>();
            services.AddScoped<IDepartmentAccessScopeProvider, FixedScope>();
        }));
    }

    private static async Task<T> PostAsync<T>(HttpClient client, string url, string idempotencyKey, object body)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = JsonContent.Create(body, body.GetType()) };
        request.Headers.Add(IdempotencyLimits.HeaderName, idempotencyKey);
        using var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<T>>())!.Data!;
    }

    private static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<T>>())!.Data!;
    }

    private static async Task<int> InsertCodeAsync(string groupName, string name)
    {
        int group = await InsertAsync(
            $"INSERT INTO [dbo].[CodeGroup] ([Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('{groupName}', 0, 1, 1)");
        return await InsertAsync(
            $"INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('{name}', {group}, 1, 0, 1, 1)");
    }

    private static Task<int> InsertQuestionAsync(string name, int questionType)
    {
        return InsertAsync(
            $"INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'{name}', {questionType}, {Department}, 0, 1, 1)");
    }

    private static async Task<int> InsertAsync(string insert)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-survey-api-test"));
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(insert + "; SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private sealed class AllowAsmPermissions : AuthorizationHandler<AsmPermissionRequirement>
    {
        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AsmPermissionRequirement requirement)
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedScope : IDepartmentAccessScopeProvider
    {
        public Task<DepartmentAccessScope?> GetScopeAsync(HttpContext httpContext, CancellationToken cancellationToken)
        {
            return Task.FromResult<DepartmentAccessScope?>(new DepartmentAccessScope([Department], []));
        }
    }
}
