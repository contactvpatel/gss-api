using System.Security.Cryptography;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class ShareLinkTokenProtectorTests
{
    private static ShareLinkTokenProtector Create(byte version, params byte[] keyVersions)
    {
        var options = new ShareLinkOptions { TokenKeyVersion = version };
        foreach (byte v in keyVersions)
        {
            options.TokenKeys[v] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        }

        return new ShareLinkTokenProtector(Options.Create(options));
    }

    [Fact]
    public void Protect_Reveal_RoundTrips()
    {
        var protector = Create(1, 1);
        byte[] raw = RandomNumberGenerator.GetBytes(16);

        var (cipher, version) = protector.Protect(42, raw);

        version.Should().Be(1);
        cipher.Should().NotEqual(raw);
        protector.Reveal(42, cipher, version).Should().Be(ShareLinkTokens.Encode(raw));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    [InlineData(17)]
    public void Protect_RawNot16Bytes_Throws(int length)
    {
        var protector = Create(1, 1);

        Action act = () => protector.Protect(42, new byte[length]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Reveal_WithOtherLinkId_ReturnsNull()
    {
        var protector = Create(1, 1);
        var (cipher, version) = protector.Protect(42, RandomNumberGenerator.GetBytes(16));

        protector.Reveal(43, cipher, version).Should().BeNull();
    }

    [Fact]
    public void Reveal_WithOtherKeyVersion_ReturnsNull()
    {
        var protector = Create(1, 1, 2);
        var (cipher, _) = protector.Protect(42, RandomNumberGenerator.GetBytes(16));

        protector.Reveal(42, cipher, 2).Should().BeNull();
    }

    [Fact]
    public void Reveal_WithRemovedKey_ReturnsNull()
    {
        var protector = Create(1, 1);
        var (cipher, _) = protector.Protect(42, RandomNumberGenerator.GetBytes(16));

        protector.Reveal(42, cipher, 9).Should().BeNull();
    }

    [Fact]
    public void Reveal_WithTamperedOrShortCipher_ReturnsNull()
    {
        var protector = Create(1, 1);
        var (cipher, version) = protector.Protect(42, RandomNumberGenerator.GetBytes(16));
        cipher[^1] ^= 1;

        protector.Reveal(42, cipher, version).Should().BeNull();
        protector.Reveal(42, [1, 2, 3], version).Should().BeNull();
    }

    [Fact]
    public void NeedsRotation_IsTrueOnlyForANonCurrentVersion()
    {
        var protector = Create(2, 1, 2);

        protector.NeedsRotation(1).Should().BeTrue();
        protector.NeedsRotation(2).Should().BeFalse();
    }
}
