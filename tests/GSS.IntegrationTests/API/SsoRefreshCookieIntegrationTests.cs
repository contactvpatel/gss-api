using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Api.Controllers;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace GSS.IntegrationTests.API;

/// <summary>
/// The refresh token travels as an HttpOnly cookie after the first renewal, including from the UI's own origin.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SsoRefreshCookieIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string RenewPath = "/api/v1/sso/renew-token";
    private const string UiOrigin = "https://app.example.org";

    [Fact]
    public async Task Renewal_SetsTheCookie_AndTheCookieAloneRenewsAgain()
    {
        using var first = await Client.PostAsJsonAsync(RenewPath, new { refreshToken = FakeSsoService.ValidRefreshToken });

        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        (await first.Content.ReadAsStringAsync()).Should().NotContain(FakeSsoService.ValidRefreshToken);
        string cookie = first.Headers.GetValues("Set-Cookie").Single();
        cookie.Should().StartWith($"{SsoController.RefreshCookieName}={FakeSsoService.ValidRefreshToken};");

        using HttpRequestMessage again = new(HttpMethod.Post, RenewPath) { Content = JsonContent.Create(new { }) };
        again.Headers.Add("Cookie", cookie.Split(';')[0]);
        using var second = await Client.SendAsync(again);

        second.StatusCode.Should().Be(HttpStatusCode.OK, await second.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task FormPostedLogout_LeavesTheCookie()
    {
        using var anonymous = Factory.CreateClient();
        anonymous.DefaultRequestHeaders.Authorization = null;
        using FormUrlEncodedContent form = new([]);

        using var response = await anonymous.PostAsync("/api/v1/sso/logout", form);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.Contains("Set-Cookie").Should().BeFalse();
    }

    [Fact]
    public async Task ConfiguredUiOrigin_MaySendCredentials()
    {
        using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["ApiPipeline:Cors:AllowedOrigins:0"] = UiOrigin })));
        using var client = host.CreateClient();
        using HttpRequestMessage preflight = new(HttpMethod.Options, RenewPath);
        preflight.Headers.Add("Origin", UiOrigin);
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

        using var response = await client.SendAsync(preflight);

        response.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(UiOrigin);
        response.Headers.GetValues("Access-Control-Allow-Credentials").Should().Equal("true");
    }
}
