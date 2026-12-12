using System.Diagnostics;
using FluentAssertions;
using GSS.Api.Helpers;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OpenTelemetry.Instrumentation.AspNetCore;
using Serilog.Events;
using Serilog.Parsing;
using Xunit;

namespace GSS.UnitTests.API.Helpers;

/// <summary>A share link token and a launch key are credentials in the URL path; logs and spans must not carry them.</summary>
[Trait("Category", TestCategories.Unit)]
public class ShareLinkTokenRedactionTests
{
    private const string Token = "AbCdEfGhIjKlMnOpQrStUv";
    private const string Launch = "c1a0c5b6-9c1d-4f0e-8c9b-000000000001";

    [Theory]
    [InlineData("/api/v1/share-links/" + Token, "/api/v1/share-links/[redacted]")]
    [InlineData("/api/v1/share-links/" + Token + "/public-launches", "/api/v1/share-links/[redacted]/public-launches")]
    [InlineData("/api/v1/share-links/" + Token + "/launches", "/api/v1/share-links/[redacted]/launches")]
    [InlineData("https://h/api/v1/share-links/" + Token + "?x=1", "https://h/api/v1/share-links/[redacted]?x=1")]
    [InlineData("/api/v1/share-links/public-launches/" + Launch + "/form", "/api/v1/share-links/public-launches/[redacted]/form")]
    [InlineData("/api/v1/share-links/launches/" + Launch + "/assets/5", "/api/v1/share-links/launches/[redacted]/assets/5")]
    [InlineData("/api/v1/share-links/public-launches/c1a0c5b69c1d4f0e8c9b000000000001/form", "/api/v1/share-links/public-launches/[redacted]/form")]
    [InlineData("/api/v1/share-links/public-launches/{" + Launch + "}/response", "/api/v1/share-links/public-launches/[redacted]/response")]
    [InlineData("/api/v1/share-links/launches/(" + Launch + ")/form", "/api/v1/share-links/launches/[redacted]/form")]
    [InlineData("/API/V1/Share-Links/" + Token + "/Public-Launches", "/API/V1/Share-Links/[redacted]/Public-Launches")]
    [InlineData("/api/v1/share-links/PUBLIC-LAUNCHES/" + Launch + "/FORM", "/api/v1/share-links/PUBLIC-LAUNCHES/[redacted]/FORM")]
    public void Redact_ReplacesTheCredentialSegment(string input, string expected)
    {
        ShareLinkTokenRedaction.Redact(input).Should().Be(expected);
    }

    [Theory]
    [InlineData("/api/v1/surveys/12/share-links")]
    [InlineData("/api/v1/surveys/12/share-links/7")]
    [InlineData("/api/v1/surveys")]
    [InlineData("")]
    [InlineData(null)]
    public void Redact_LeavesOtherPathsAlone(string? input)
    {
        ShareLinkTokenRedaction.Redact(input).Should().Be(input);
    }

    [Fact]
    public void LogEnricher_RedactsEveryStringProperty_ScopesIncluded()
    {
        var template = new MessageTemplateParser().Parse("Request starting {Path}");
        var logEvent = new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null, template,
        [
            new LogEventProperty("Path", new ScalarValue("/api/v1/share-links/" + Token + "/public-launches")),
            new LogEventProperty("RequestPath", new ScalarValue("/api/v1/share-links/" + Token)),
            new LogEventProperty("Method", new ScalarValue("POST")),
            new LogEventProperty("Count", new ScalarValue(3))
        ]);

        new ShareLinkTokenLogEnricher().Enrich(logEvent, null!);

        logEvent.RenderMessage().Should().Be("Request starting \"/api/v1/share-links/[redacted]/public-launches\"");
        ((ScalarValue)logEvent.Properties["RequestPath"]).Value.Should().Be("/api/v1/share-links/[redacted]");
        ((ScalarValue)logEvent.Properties["Method"]).Value.Should().Be("POST");
        ((ScalarValue)logEvent.Properties["Count"]).Value.Should().Be(3);
    }

    [Fact]
    public void TraceHook_KeepsThePackagesEnrichment_ThenRedactsThePathTags()
    {
        var services = new ServiceCollection();
        bool packageRan = false;
        // What the OpenTelemetry.NET package does: sets the path tags from the raw request.
        services.Configure<AspNetCoreTraceInstrumentationOptions>(o => o.EnrichWithHttpRequest = (activity, request) =>
        {
            packageRan = true;
            activity.SetTag("url.path", request.Path.Value);
            activity.SetTag("url.full", "https://h" + request.Path.Value + "?a=1");
            activity.SetTag("http.request.method", "GET");
        });
        services.AddShareLinkTokenTraceRedaction();
        var options = services.BuildServiceProvider().GetRequiredService<IOptions<AspNetCoreTraceInstrumentationOptions>>().Value;
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/share-links/" + Token + "/launches";
        using var activity = new Activity("test");

        options.EnrichWithHttpRequest!(activity, context.Request);

        packageRan.Should().BeTrue();
        activity.GetTagItem("url.path").Should().Be("/api/v1/share-links/[redacted]/launches");
        activity.GetTagItem("url.full").Should().Be("https://h/api/v1/share-links/[redacted]/launches?a=1");
        activity.GetTagItem("http.request.method").Should().Be("GET");
    }

    [Theory]
    [InlineData("/api/v1/share-links/public-launches/c1a0c5b69c1d4f0e8c9b000000000001/form")]
    [InlineData("/api/v1/share-links/launches/{" + Launch + "}/form")]
    [InlineData("/API/V1/SHARE-LINKS/" + Token)]
    public void TraceTags_AreRedacted_ForEveryKeyForm(string path)
    {
        using var activity = new Activity("test");
        activity.SetTag("url.path", path);
        activity.SetTag("url.full", "https://h" + path + "?a=1");

        ShareLinkTokenRedaction.RedactTags(activity);

        activity.GetTagItem("url.path").Should().Be(ShareLinkTokenRedaction.Redact(path)).And.BeOfType<string>().Which.Should().Contain("[redacted]");
        ((string)activity.GetTagItem("url.full")!).Should().Contain("[redacted]").And.EndWith("?a=1");
    }

    [Fact]
    public void TraceHook_WithoutAPackageEnrichment_StillRedactsTheTagsTheInstrumentationSet()
    {
        var services = new ServiceCollection().AddShareLinkTokenTraceRedaction();
        var options = services.BuildServiceProvider().GetRequiredService<IOptions<AspNetCoreTraceInstrumentationOptions>>().Value;
        using var activity = new Activity("test");
        activity.SetTag("url.path", "/api/v1/share-links/" + Token);

        options.EnrichWithHttpRequest!(activity, new DefaultHttpContext().Request);

        activity.GetTagItem("url.path").Should().Be("/api/v1/share-links/[redacted]");
    }
}
