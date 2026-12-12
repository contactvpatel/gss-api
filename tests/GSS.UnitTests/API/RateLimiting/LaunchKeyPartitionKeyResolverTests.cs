using System.Security.Claims;
using ApiPipeline.NET;
using FluentAssertions;
using GSS.Api.RateLimiting;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace GSS.UnitTests.API.RateLimiting;

/// <summary>
/// An anonymous share-link launch request is limited per launch key, not per client IP: one QR code means a whole
/// crowd behind one NAT address, and the launch key is what one respondent holds.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class LaunchKeyPartitionKeyResolverTests
{
    private static readonly Guid Launch = Guid.Parse("C1A0C5B6-9C1D-4F0E-8C9B-000000000001");
    private readonly LaunchKeyPartitionKeyResolver _resolver = new();

    private static ApiPipelineRateLimitPolicy Policy(string name) => new() { Name = name };

    private static DefaultHttpContext Request(object? launchKey, bool authenticated = false)
    {
        var context = new DefaultHttpContext();
        if (launchKey is not null)
        {
            context.Request.RouteValues["launchKey"] = launchKey;
        }

        if (authenticated)
        {
            context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "900")], "test"));
        }

        return context;
    }

    [Theory]
    [InlineData("share-link-save")]
    [InlineData("share-link-open")]
    public void AnonymousLaunchRequest_IsKeyedByTheLaunchKey(string policy)
    {
        var key = _resolver.Resolve(Request(Launch.ToString()), Policy(policy));

        key.Should().NotBeNull();
        key!.Type.Should().Be("launch");
        key.Value.Should().Be(Launch.ToString("N"));
        _resolver.Resolve(Request(Guid.NewGuid().ToString()), Policy(policy))!.Value.Should().NotBe(key.Value);
    }

    [Fact]
    public void SignedInRequest_FallsBackToTheirOwnBucket()
    {
        _resolver.Resolve(Request(Launch.ToString(), authenticated: true), Policy("share-link-save")).Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public void RequestWithoutAValidLaunchKey_FallsBackToTheClientIp(string? launchKey)
    {
        _resolver.Resolve(Request(launchKey), Policy("share-link-save")).Should().BeNull();
    }

    [Theory]
    [InlineData("global")]
    [InlineData("renew")]
    public void OtherPolicies_AreLeftToTheBuiltInChain(string policy)
    {
        _resolver.Resolve(Request(Launch.ToString()), Policy(policy)).Should().BeNull();
    }
}
