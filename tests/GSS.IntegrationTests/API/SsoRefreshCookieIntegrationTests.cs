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
/// The refresh token travels only as an HttpOnly cookie, set by the code exchange and every renewal, including from the
/// UI's own origin.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SsoRefreshCookieIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string RenewPath = "/api/v1/sso/renew-token";
    private const string UiOrigin = "https://app.example.org";

    [Fact]
    public async Task CodeExchange_SetsTheCookie_AndLeavesTheRefreshTokenOutOfTheBody()
    {
        using HttpRequestMessage exchange = new(HttpMethod.Post, "/api/v1/sso/token");
        exchange.Headers.Add("X-Authorization-Code", "good-code");
        exchange.Headers.Add("X-Code-Verifier", "correct-verifier");

        using var response = await Client.SendAsync(exchange);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await response.Content.ReadAsStringAsync()).Should().NotContain(FakeSsoV2Service.ValidRefreshToken);
        response.Headers.GetValues("Set-Cookie").Single().Should()
            .StartWith($"{SsoController.RefreshCookieName}={FakeSsoV2Service.ValidRefreshToken};").And.Contain("httponly");
    }

    [Fact]
    public async Task Renewal_SetsTheCookie_AndTheCookieAloneRenewsAgain()
    {
        using var first = await Client.PostAsJsonAsync(RenewPath, new { refreshToken = FakeSsoV2Service.ValidRefreshToken });

        first.StatusCode.Should().Be(HttpStatusCode.OK, await first.Content.ReadAsStringAsync());
        (await first.Content.ReadAsStringAsync()).Should().NotContain(FakeSsoV2Service.ValidRefreshToken);
        string cookie = first.Headers.GetValues("Set-Cookie").Single();
        cookie.Should().StartWith($"{SsoController.RefreshCookieName}={FakeSsoV2Service.ValidRefreshToken};");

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
