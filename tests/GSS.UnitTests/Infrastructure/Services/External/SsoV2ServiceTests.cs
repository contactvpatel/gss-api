using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Services.External;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Services.External;

[Trait("Category", TestCategories.Unit)]
public class SsoV2ServiceTests
{
    private const string ClientId = "gss:client";
    private const string Redirect = "http://localhost:4200/auth/callback";
    private static readonly SsoV2ServiceOptions Config = new()
    {
        Url = TestJwt.Issuer,
        Issuer = TestJwt.Issuer,
        ClientId = ClientId,
        ClientSecret = "test+secret",
        RedirectUri = Redirect,
        Endpoint = new() { Token = "oauth2/token", Introspect = "oauth2/introspect", Revoke = "oauth2/revoke" }
    };

    [Fact]
    public async Task ExchangeCode_SendsPkceFormWithBasicCredentialsAndMapsTokens()
    {
        var identity = TestJwt.CreateSigned(claims: new Dictionary<string, object> { ["sub"] = "gss-user" },
            expires: DateTime.UtcNow.AddHours(1), audience: ClientId);
        var access = CreateAccessToken();
        Handler handler = new(HttpStatusCode.OK, JsonSerializer.Serialize(new
        {
            access_token = access,
            refresh_token = "refresh",
            id_token = identity,
            expires_in = 3600,
            scope = "openid",
            token_type = "Bearer"
        }));
        var result = await Service(handler).ExchangeCodeAsync("code+1", "verifier/1");

        AssertForm(handler, "oauth2/token", new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = "code+1",
            ["code_verifier"] = "verifier/1",
            ["redirect_uri"] = Redirect
        });
        result!.AccessToken.Should().Be(access);
        result.RefreshToken.Should().Be("refresh");
        result.IdToken.Should().Be(identity);
        result.ExpiresIn.Should().Be(3600);
        result.Scope.Should().Be("openid");
        result.TokenType.Should().Be("Bearer");
    }

    [Theory]
    [InlineData("{}", "")]
    [InlineData("""{"access_token":"access","refresh_token":"r","expires_in":3600}""", "")]
    [InlineData("""{"access_token":"access","refresh_token":"r","id_token":"bad","expires_in":3600}""", "")]
    [InlineData("", "another-client")]
    public async Task ExchangeCode_RejectsUnusableResponses(string body, string audience)
    {
        if (audience.Length > 0)
        {
            body = JsonSerializer.Serialize(new
            {
                access_token = "a",
                refresh_token = "r",
                expires_in = 3600,
                id_token = TestJwt.CreateSigned(expires: DateTime.UtcNow.AddHours(1), audience: audience)
            });
        }

        Func<Task> call = () => Service(new(HttpStatusCode.OK, body)).ExchangeCodeAsync("code", "verifier");
        await call.Should().ThrowAsync<ExternalServiceException>();
    }

    [Theory]
    [InlineData(null, "previous")]
    [InlineData("rotated", "rotated")]
    public async Task Renew_SendsOnlyRefreshGrantAndNormalizesRotation(string? rotated, string expected)
    {
        Handler handler = new(HttpStatusCode.OK, JsonSerializer.Serialize(new
        {
            access_token = CreateAccessToken(),
            expires_in = 10,
            refresh_token = rotated
        }));
        var result = await Service(handler).RenewTokenAsync("previous");
        AssertForm(handler, "oauth2/token", new() { ["grant_type"] = "refresh_token", ["refresh_token"] = "previous" });
        result!.RefreshToken.Should().Be(expected);
        result.IdToken.Should().BeNull();
    }

    [Fact]
    public async Task Renew_WithUnusableAccessToken_ThrowsDependencyError()
    {
        var service = Service(new(HttpStatusCode.OK, """{"access_token":"a","expires_in":3600}"""));

        Func<Task> act = () => service.RenewTokenAsync("previous");

        await act.Should().ThrowAsync<ExternalServiceException>();
    }

    private static string CreateAccessToken()
    {
        return TestJwt.CreateSigned(claims: new Dictionary<string, object> { ["pid"] = "42" },
            expires: DateTime.UtcNow.AddHours(1));
    }

    [Theory]
    [InlineData("""{"active":true,"client_id":"gss:client"}""", true)]
    [InlineData("""{"active":false}""", false)]
    [InlineData("""{"active":true,"client_id":"another"}""", false)]
    public async Task Validate_RequiresActiveVerdictForRegisteredClient(string body, bool valid)
    {
        Handler handler = new(HttpStatusCode.OK, body);
        (await Service(handler).ValidateTokenAsync("access")).Should().Be(valid);
        AssertForm(handler, "oauth2/introspect", new() { ["token"] = "access", ["token_type_hint"] = "access_token" });
    }

    [Fact]
    public async Task Logout_RevokesAccessToken()
    {
        Handler handler = new(HttpStatusCode.OK, "");
        await Service(handler).LogoutAsync("access");
        AssertForm(handler, "oauth2/revoke", new() { ["token"] = "access" });
    }

    [Fact]
    public async Task InvalidGrant_RefusesExchangeAndRenew()
    {
        var service = Service(new(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}"""));
        (await service.ExchangeCodeAsync("code", "verifier")).Should().BeNull();
        (await service.RenewTokenAsync("refresh")).Should().BeNull();
    }

    [Fact]
    public async Task InvalidGrant_OutsideTheTokenEndpoint_IsAFailureNotAVerdict()
    {
        var service = Service(new(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}"""));

        await ((Func<Task>)(() => service.ValidateTokenAsync("access"))).Should().ThrowAsync<ExternalServiceException>();
        await ((Func<Task>)(() => service.LogoutAsync("access"))).Should().ThrowAsync<ExternalServiceException>();
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":"invalid_client","error_description":"sentinel-secret"}""")]
    [InlineData(HttpStatusCode.BadRequest, "sentinel-secret")]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"sentinel-secret"}""")]
    [InlineData(HttpStatusCode.Forbidden, "sentinel-secret")]
    [InlineData(HttpStatusCode.NotFound, "sentinel-secret")]
    [InlineData(HttpStatusCode.TooManyRequests, "sentinel-secret")]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":"invalid_grant","error_description":"sentinel-secret"}""")]
    public async Task UpstreamFailures_AreDistinctFromUserRejectionAndNeverEchoResponse(HttpStatusCode status, string body)
    {
        var service = Service(new(status, body));
        Func<Task>[] operations = [() => service.ExchangeCodeAsync("code", "verifier"), () => service.RenewTokenAsync("refresh"),
            () => service.ValidateTokenAsync("access"), () => service.LogoutAsync("access")];
        foreach (var operation in operations)
        {
            var error = (await operation.Should().ThrowAsync<ExternalServiceException>()).Which;
            error.ToString().Should().NotContain("sentinel-secret");
        }
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"active":"true"}""")]
    [InlineData("""{"active":true}""")]
    [InlineData("sentinel-secret")]
    public async Task InvalidIntrospectionPayload_IsAnUpstreamFailure(string body)
    {
        Func<Task> operation = () => Service(new(HttpStatusCode.OK, body)).ValidateTokenAsync("token");
        (await operation.Should().ThrowAsync<ExternalServiceException>()).Which.ToString().Should().NotContain("sentinel-secret");
    }

    private static SsoV2Service Service(Handler handler) => new(
        new HttpClient(handler) { BaseAddress = new Uri(TestJwt.Issuer) }, Mock.Of<IDapperTransactionManager>(),
        Options.Create(Config), TimeProvider.System, NullLogger<SsoV2Service>.Instance);

    private static void AssertForm(Handler handler, string path, Dictionary<string, string> expected)
    {
        handler.Method.Should().Be(HttpMethod.Post);
        handler.Uri.Should().Be(new Uri($"{TestJwt.Issuer}/{path}"));
        handler.MediaType.Should().Be("application/x-www-form-urlencoded");
        handler.Authorization.Should().Be("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("gss%3Aclient:test%2Bsecret")));
        handler.Form.Should().BeEquivalentTo(expected);
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? Uri { get; private set; }
        public string? MediaType { get; private set; }
        public string? Authorization { get; private set; }
        public Dictionary<string, string>? Form { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            MediaType = request.Content?.Headers.ContentType?.MediaType;
            Authorization = request.Headers.Authorization?.ToString();
            string content = await request.Content!.ReadAsStringAsync(cancellationToken);
            Form = content.Split('&').Select(pair => pair.Split('=', 2)).ToDictionary(pair => pair[0], pair => WebUtility.UrlDecode(pair[1]));
            return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
