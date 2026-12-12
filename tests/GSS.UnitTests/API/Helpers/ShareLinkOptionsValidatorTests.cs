using FluentAssertions;
using GSS.Api.Helpers;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace GSS.UnitTests.API.Helpers;

/// <summary>The UI base URL is blank or external HTTPS; a local UI is allowed in Development and Testing only.</summary>
[Trait("Category", TestCategories.Unit)]
public class ShareLinkOptionsValidatorTests
{
    private static ValidateOptionsResult Validate(string environment, string url) =>
        new ShareLinkOptionsValidator(Options.Create(new AppSettingModel { Environment = environment }))
            .Validate(null, new ShareLinkOptions { UiBaseUrl = url });

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("QA")]
    [InlineData("UAT")]
    [InlineData("Production")]
    public void BlankOrExternalHttps_PassesEverywhere(string environment)
    {
        Validate(environment, "").Succeeded.Should().BeTrue();
        Validate(environment, "https://gss.example.org").Succeeded.Should().BeTrue();
        Validate(environment, "https://gss.example.org/").Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void LocalUrl_InDevelopmentAndTesting_Passes(string environment)
    {
        Validate(environment, "https://localhost:4200").Succeeded.Should().BeTrue();
        Validate(environment, "http://localhost:4200").Succeeded.Should().BeTrue();
        Validate(environment, "http://192.168.1.20:4200").Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData("QA")]
    [InlineData("UAT")]
    [InlineData("Production")]
    public void LocalOrPlainHttpUrl_OutsideDevelopmentAndTesting_FailsNamingTheKey(string environment)
    {
        foreach (string url in new[] { "https://localhost:4200", "http://gss.example.org", "https://10.0.0.5" })
        {
            var result = Validate(environment, url);

            result.Failed.Should().BeTrue();
            result.FailureMessage.Should().Contain("ShareLinks:UiBaseUrl");
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void NotAUrl_OrAnotherScheme_FailsEverywhere(string environment)
    {
        Validate(environment, "not a url").Failed.Should().BeTrue();
        Validate(environment, "ftp://gss.example.org").Failed.Should().BeTrue();
    }
}
