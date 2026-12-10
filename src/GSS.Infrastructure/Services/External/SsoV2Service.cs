using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GSS.Core.Models;
using GSS.Infrastructure.Helpers;
using GSS.Infrastructure.Interfaces;
using GSS.Util;
using GSS.Util.Models;
using GSS.Util.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GSS.Infrastructure.Services.External;

/// <summary>Confidential OAuth client for WSO2 authorization-code exchange, refresh, introspection and revocation.</summary>
public class SsoV2Service(
    HttpClient httpClient,
    IDapperTransactionManager transactionManager,
    IOptions<SsoV2ServiceOptions> options,
    TimeProvider timeProvider,
    ILogger<SsoV2Service> logger) : HttpServiceBase(httpClient, transactionManager, logger, ConfigurationKeys.SsoV2Service), Core.Interfaces.Services.ISsoV2Service
{
    /// <inheritdoc />
    public Task<SsoAuthResponse?> ExchangeCodeAsync(string code, string verifier, CancellationToken cancellationToken = default)
    {
        return RequestTokensAsync(new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["code_verifier"] = verifier,
            ["redirect_uri"] = options.Value.RedirectUri
        }, null, cancellationToken);
    }

    /// <inheritdoc />
    public Task<SsoAuthResponse?> RenewTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        return RequestTokensAsync(new()
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken
        }, refreshToken, cancellationToken);
    }

    private Task<SsoAuthResponse?> RequestTokensAsync(Dictionary<string, string> form, string? previousRefreshToken, CancellationToken cancellationToken)
    {
        string endpoint = options.Value.Endpoint.Token;
        return PostOAuthAsync<SsoAuthResponse?>(endpoint, form, async (response, ct) =>
        {
            // The only non-2xx answer EnsureSuccessAsync lets through: the user must sign in again.
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                return null;
            }

            using var payload = await ReadPayloadAsync(response, endpoint, ct).ConfigureAwait(false);
            SsoAuthResponse? tokens;
            try
            {
                tokens = payload.RootElement.Deserialize(JsonContext.Default.SsoAuthResponse);
            }
            catch (JsonException)
            {
                throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "malformed token response");
            }

            if (tokens is null || tokens.ExpiresIn <= 0 ||
                (tokens.TokenType is not null && !string.Equals(tokens.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase)))
            {
                throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "missing or unusable access token metadata");
            }

            string issuer = options.Value.Issuer;
            var now = timeProvider.GetUtcNow();
            var access = JwtTokenHelper.ParseSignedToken(tokens.AccessToken, issuer);
            if (access is null || JwtTokenHelper.GetTokenExpiration(access) is not { } accessExpiry || accessExpiry <= now ||
                !int.TryParse(JwtTokenHelper.GetUserId(access), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "missing or unusable access token");
            }

            if (string.IsNullOrWhiteSpace(tokens.RefreshToken))
            {
                tokens.RefreshToken = previousRefreshToken ?? throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "missing refresh token");
            }

            if (previousRefreshToken is null || tokens.IdToken is not null)
            {
                var identity = JwtTokenHelper.ParseSignedToken(tokens.IdToken ?? string.Empty, issuer);
                string clientId = options.Value.ClientId;
                string? authorizedParty = JwtTokenHelper.GetClaimValue(identity, "azp");
                if (identity is null || string.IsNullOrWhiteSpace(identity.Subject) ||
                    !identity.Audiences.Contains(clientId, StringComparer.Ordinal) ||
                    ((identity.Audiences.Skip(1).Any() || authorizedParty is not null) && authorizedParty != clientId) ||
                    JwtTokenHelper.GetTokenExpiration(identity) is not { } identityExpiry || identityExpiry <= now)
                {
                    throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "missing or unusable ID token");
                }
            }

            return tokens;
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task<bool> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Task.FromResult(false);
        }

        string endpoint = options.Value.Endpoint.Introspect;
        return PostOAuthAsync(endpoint, new() { ["token"] = token, ["token_type_hint"] = "access_token" }, async (response, ct) =>
        {
            using var payload = await ReadPayloadAsync(response, endpoint, ct).ConfigureAwait(false);
            var root = payload.RootElement;
            if (!root.TryGetProperty("active", out var active) || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "missing active verdict");
            }

            if (!active.GetBoolean())
            {
                return false;
            }

            if (!root.TryGetProperty("client_id", out var client) || client.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(client.GetString()))
            {
                throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "active token response has no client ID");
            }

            return string.Equals(client.GetString(), options.Value.ClientId, StringComparison.Ordinal);
        }, cancellationToken);
    }

    /// <inheritdoc />
    public Task LogoutAsync(string token, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        return PostOAuthAsync(options.Value.Endpoint.Revoke, new() { ["token"] = token }, (_, _) => Task.FromResult(true), cancellationToken);
    }

    /// <summary>Form POST with the client credentials in the Basic header (RFC 6749 section 2.3.1).</summary>
    private Task<T> PostOAuthAsync<T>(string endpoint, Dictionary<string, string> form,
        Func<HttpResponseMessage, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        var cfg = options.Value;
        string credentials = $"{WebUtility.UrlEncode(cfg.ClientId)}:{WebUtility.UrlEncode(cfg.ClientSecret)}";
        return PostFormAsync(endpoint, form,
            request => request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials))),
            read, cancellationToken);
    }

    /// <summary>
    /// Lets a token-endpoint <c>invalid_grant</c> (400) through to the reader, which answers null. Any other non-2xx
    /// throws with the status only: WSO2 can echo credentials or code details in an error body or reason phrase.
    /// </summary>
    protected override async Task EnsureSuccessAsync(HttpResponseMessage response, string endpoint, string operation, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode ||
            (endpoint == options.Value.Endpoint.Token && await IsInvalidGrantAsync(response, cancellationToken).ConfigureAwait(false)))
        {
            return;
        }

        throw new HttpRequestException("The OAuth endpoint returned an unsuccessful status.", null, response.StatusCode);
    }

    private static async Task<bool> IsInvalidGrantAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.StatusCode != HttpStatusCode.BadRequest)
        {
            return false;
        }

        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var body = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return body.RootElement.ValueKind == JsonValueKind.Object &&
                body.RootElement.TryGetProperty("error", out var error) &&
                error.ValueKind == JsonValueKind.String &&
                error.GetString() == "invalid_grant";
        }
        catch (JsonException)
        {
            // Not an OAuth error body: a failure, never a verdict on the grant.
            return false;
        }
    }

    private async Task<JsonDocument> ReadPayloadAsync(HttpResponseMessage response, string endpoint, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
        }
        catch (JsonException)
        {
            // Drop the upstream text, including parser diagnostics.
        }

        throw UnsuccessfulResponse(endpoint, HttpMethod.Post, "malformed OAuth response");
    }
}
