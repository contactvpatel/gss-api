using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Request DTOs are validated by FluentValidation only: one bad field yields one error, never a duplicate
/// from DataAnnotations (explicit attributes or MVC's implicit [Required] on non-nullable strings).
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class RequestValidationIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    [Fact]
    public async Task InvalidField_Empty_Returns400WithSingleError()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;

        HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/survey-themes", new SaveSurveyThemeDto { DepartmentId = Department, Name = "", Tokens = new Dictionary<string, System.Text.Json.JsonElement>(), LockedPaths = [] });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        Response<object>? body = await response.Content.ReadFromJsonAsync<Response<object>>();
        body!.Succeeded.Should().BeFalse();
        body.Errors.Should().ContainSingle()
            .Which.Message.Should().StartWith("Name:");
    }

    /// <summary>SSO decides the length of its tokens, so the API sets none: a long one is refused by SSO, not by validation.</summary>
    [Fact]
    public async Task LongRefreshToken_IsLeftToSso()
    {
        HttpResponseMessage response = await Client.PostAsJsonAsync("/api/v1/sso/renew-token", new { refreshToken = new string('a', 20_000) });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
