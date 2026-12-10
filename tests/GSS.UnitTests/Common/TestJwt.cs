using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GSS.UnitTests.Common;

/// <summary>
/// Test JWTs built with <see cref="JsonWebTokenHandler"/>: unsigned, and no exp/nbf/iat unless given.
/// </summary>
public static class TestJwt
{
    private static readonly JsonWebTokenHandler Handler = new() { SetDefaultTimesOnTokenCreation = false };

    public const string Issuer = "https://sso.example.com";
    private static readonly SigningCredentials SigningCredentials = new(
        new SymmetricSecurityKey(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)), SecurityAlgorithms.HmacSha256);

    /// <summary>Unsigned token (<c>header.payload.</c>).</summary>
    public static string Create(
        IDictionary<string, object>? claims = null,
        DateTime? expires = null,
        DateTime? notBefore = null,
        string? issuer = null,
        string? audience = null)
    {
        return Handler.CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            Expires = expires,
            NotBefore = notBefore,
            Issuer = issuer,
            Audience = audience
        });
    }

    /// <summary>Signed test token from the configured test issuer.</summary>
    public static string CreateSigned(
        IDictionary<string, object>? claims = null,
        DateTime? expires = null,
        DateTime? notBefore = null,
        string? issuer = null,
        string? audience = null)
    {
        return Handler.CreateToken(new SecurityTokenDescriptor
        {
            Claims = claims,
            Expires = expires,
            NotBefore = notBefore,
            Issuer = issuer ?? Issuer,
            Audience = audience,
            SigningCredentials = SigningCredentials
        });
    }
}
