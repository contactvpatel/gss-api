using System.Net;
using System.Net.Http.Json;
using Dapper;
using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Models;
using GSS.Core.Helpers;
using GSS.Core.Interfaces.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;

namespace GSS.IntegrationTests.Fixtures;

/// <summary>
/// What the survey API tests share: a host with ASM permission and department scope faked (they need MIS and ASM) and
/// MIS organization data faked, requests that expect success, and seed rows.
/// </summary>
public static class SurveyApi
{
    /// <summary>The one department the faked caller manages.</summary>
    public const int Department = 30;

    public static WebApplicationFactory<GSS.Api.Program> CreateHost(WebAppFactory factory)
    {
        return factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            var handler = services.Single(d => d.ImplementationType == typeof(AsmPermissionHandler));
            services.Remove(handler);
            services.AddSingleton<IAuthorizationHandler, AllowAsmPermissions>();
            services.AddScoped<IDepartmentAccessScopeProvider, FixedScope>();
            services.AddSingleton<IMisService, FakeMisService>();
        }));
    }

    /// <summary>A POST with an idempotency key that must answer 201.</summary>
    public static async Task<T> PostAsync<T>(HttpClient client, string url, string idempotencyKey, object body)
    {
        using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = JsonContent.Create(body, body.GetType()) };
        request.Headers.Add(IdempotencyLimits.HeaderName, idempotencyKey);
        using var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<T>>())!.Data!;
    }

    /// <summary>A GET that must answer 200.</summary>
    public static async Task<T> GetAsync<T>(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<T>>())!.Data!;
    }

    /// <summary>A code in a new group of the given name.</summary>
    public static async Task<int> InsertCodeAsync(string groupName, string name)
    {
        int group = await InsertAsync(
            $"INSERT INTO [dbo].[CodeGroup] ([Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('{groupName}', 0, 1, 1)");
        return await InsertAsync(
            $"INSERT INTO [dbo].[Code] ([Name], [CodeGroupId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('{name}', {group}, 1, 0, 1, 1)");
    }

    /// <summary>An active question of <see cref="Department"/>.</summary>
    public static Task<int> InsertQuestionAsync(string name, int questionType)
    {
        return InsertAsync(
            $"INSERT INTO [dbo].[Question] ([Name], [QuestionTypeId], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'{name}', {questionType}, {Department}, 0, 1, 1)");
    }

    /// <summary>Runs an INSERT and returns the new identity.</summary>
    public static async Task<int> InsertAsync(string insert)
    {
        return await ScalarAsync<int>(insert + "; SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    public static async Task<T> ScalarAsync<T>(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-survey-api-test"));
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql) ?? throw new InvalidOperationException("No value returned.");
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
