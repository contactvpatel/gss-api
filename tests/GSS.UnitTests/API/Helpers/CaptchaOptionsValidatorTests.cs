using FluentAssertions;
using GSS.Api.Helpers;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace GSS.UnitTests.API.Helpers;

/// <summary>Cloudflare's always-pass Turnstile keys are for Development and Testing only.</summary>
[Trait("Category", TestCategories.Unit)]
public class CaptchaOptionsValidatorTests
{
    private const string RealSecret = "0x4AAAAAAAreal-secret-value";
    private const string RealSite = "0x4AAAAAAAreal-site";
    private static readonly string AlwaysPassSecret = "1x" + new string('0', 31) + "AA";
    private static readonly string AlwaysFailSecret = "2x" + new string('0', 31) + "AA";
    private static readonly string ChallengeSecret = "3x" + new string('0', 31) + "AA";

    private static ValidateOptionsResult Validate(string environment, string siteKey, string secretKey) =>
        new CaptchaOptionsValidator(Options.Create(new AppSettingModel { Environment = environment }))
            .Validate(null, new CaptchaOptions { SiteKey = siteKey, SecretKey = secretKey });

    [Theory]
    [InlineData("QA")]
    [InlineData("UAT")]
    [InlineData("Production")]
    public void TestSecret_OutsideDevelopmentAndTesting_FailsNamingTheKey(string environment)
    {
        foreach (string secret in new[] { AlwaysPassSecret, AlwaysFailSecret, ChallengeSecret })
        {
            var result = Validate(environment, RealSite, secret);

            result.Failed.Should().BeTrue();
            result.FailureMessage.Should().Contain("Captcha:SecretKey").And.NotContain("Captcha:SiteKey");
        }
    }

    [Theory]
    [InlineData("1x00000000000000000000AA")]
    [InlineData("2x00000000000000000000AB")]
    [InlineData("3x00000000000000000000FF")]
    public void TestSiteKey_InProduction_FailsNamingTheKey(string siteKey)
    {
        var result = Validate("Production", siteKey, RealSecret);

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("Captcha:SiteKey").And.NotContain("Captcha:SecretKey");
    }

    [Fact]
    public void BothTestKeys_InQA_ReportBoth()
    {
        Validate("QA", "1x00000000000000000000AA", AlwaysPassSecret).Failures.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void TestKeys_InDevelopmentAndTesting_Pass(string environment)
    {
        Validate(environment, "1x00000000000000000000AA", AlwaysPassSecret).Succeeded.Should().BeTrue();
    }

    [Fact]
    public void RealKeys_AnywhereAndTheIntegrationTestKeys_Pass()
    {
        Validate("Production", RealSite, RealSecret).Succeeded.Should().BeTrue();
        Validate("Production", "test-captcha-site-key", "test-only-captcha-secret").Succeeded.Should().BeTrue();
    }
}
