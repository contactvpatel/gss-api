using System.Security.Cryptography;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class ShareLinkTokensTests
{
    [Fact]
    public void Generate_Is22Base64UrlChars()
    {
        string token = ShareLinkTokens.Generate();

        token.Should().MatchRegex("^[A-Za-z0-9_-]{22}$");
        ShareLinkTokens.TryParse(token, out byte[] raw).Should().BeTrue();
        raw.Should().HaveCount(16);
    }

    [Fact]
    public void Generate_TwiceDiffers()
    {
        ShareLinkTokens.Generate().Should().NotBe(ShareLinkTokens.Generate());
    }

    [Fact]
    public void Encode_RoundTripsThroughTryParse()
    {
        byte[] raw = RandomNumberGenerator.GetBytes(16);

        ShareLinkTokens.TryParse(ShareLinkTokens.Encode(raw), out byte[] parsed).Should().BeTrue();

        parsed.Should().Equal(raw);
    }

    [Theory]
    [InlineData("")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAA+A")]
    [InlineData("AAAAAAAAAAAAAAAAAAAA/A")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAB")]
    public void TryParse_RejectsWrongLengthAlphabetOrNonCanonicalTrailingBits(string token)
    {
        ShareLinkTokens.TryParse(token, out _).Should().BeFalse();
    }

    [Fact]
    public void Hash_IsSha256OfRawBytes()
    {
        byte[] raw = RandomNumberGenerator.GetBytes(16);

        ShareLinkTokens.Hash(raw).Should().Equal(SHA256.HashData(raw));
    }
}
