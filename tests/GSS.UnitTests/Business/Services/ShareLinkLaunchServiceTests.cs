using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class ShareLinkLaunchServiceTests
{
    private const int SurveyId = 12;
    private const int PersonId = 900;
    private static readonly DateTime Now = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid LinkApplication = Guid.Parse("5B1A40A4-77E6-4B4D-9B0A-1D3B5D1C2E01");
    private static readonly Guid OtherLinkApplication = Guid.Parse("5B1A40A4-77E6-4B4D-9B0A-1D3B5D1C2E02");

    private readonly Mock<ISurveyShareLinkRepository> _links = new();
    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyResponseRepository> _responses = new();
    private readonly Mock<ISurveyRenderService> _render = new();
    private readonly Mock<ISurveyLaunchService> _launches = new();
    private readonly Mock<ISurveyLaunchRepository> _launchRows = new();
    private readonly Mock<ICaptchaVerifier> _captcha = new();
    private readonly ShareLinkOptions _options = new();
    private readonly CaptchaOptions _captchaOptions = new() { SiteKey = "site-key-1", SecretKey = "secret" };
    private readonly List<string> _calls = [];
    private readonly ShareLinkLaunchService _service;
    private readonly string _token = ShareLinkTokens.Generate();
    private SurveyShareLink _link;
    private SurveyLaunchRecord? _createdLaunch;
    private SurveyLaunchRecord? _storedLaunch;

    public ShareLinkLaunchServiceTests()
    {
        _link = Link(ShareLinkAccessModes.Sso);
        ShareLinkTokens.TryParse(_token, out byte[] raw).Should().BeTrue();
        byte[] hash = ShareLinkTokens.Hash(raw);
        _links.Setup(r => r.GetByTokenHashAsync(It.Is<byte[]>(h => h.SequenceEqual(hash)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _link);
        _links.Setup(r => r.GetSsoApplicationIdsAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([LinkApplication, OtherLinkApplication]);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, Name = "Event feedback", IsActive = true });
        _responses.Setup(r => r.CountByApplicationIdsAsync(SurveyId, It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _render.Setup(r => r.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyRenderDto>.Success(Render(Question("Text Box", "Name"))));
        _launches.Setup(l => l.CreateAsync(It.IsAny<SurveyLaunchRecord>(), It.IsAny<SurveyRenderDto>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyLaunchRecord launch, SurveyRenderDto _, CancellationToken _) =>
            {
                _createdLaunch = launch;
                return Result<SurveyLaunchFormDto>.Success(new SurveyLaunchFormDto { LaunchId = launch.LaunchKey, ExpiresAt = launch.ExpiresAt });
            });

        _captcha.Setup(c => c.VerifyAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("captcha"))
            .ReturnsAsync(CaptchaResult.Passed);
        _launchRows.Setup(r => r.AddAsync(It.IsAny<SurveyLaunchRecord>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("store"))
            .ReturnsAsync((SurveyLaunchRecord launch, CancellationToken _) => _storedLaunch = launch);

        _service = new ShareLinkLaunchService(
            _links.Object,
            _surveys.Object,
            _responses.Object,
            _launchRows.Object,
            _render.Object,
            _launches.Object,
            _captcha.Object,
            Options.Create(_options),
            Options.Create(_captchaOptions),
            new ManualTimeProvider(new DateTimeOffset(Now)),
            NullLogger<ShareLinkLaunchService>.Instance);
    }

    private static SurveyShareLink Link(string mode) => new()
    {
        SurveyShareLinkId = 7,
        SurveyId = SurveyId,
        ApplicationId = LinkApplication,
        AccessMode = mode,
        Label = "Poster",
        IsActive = true
    };

    private static SurveyQuestionDto Question(string type, string name) => new() { QuestionTypeName = type, Name = name };

    private static SurveyRenderDto Render(params SurveyQuestionDto[] questions) => new() { SurveyId = SurveyId, Name = "Event feedback", Questions = questions };

    private void HasResponse() =>
        _responses.Setup(r => r.FindLinkResponseAsync(
                SurveyId, It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { LinkApplication, OtherLinkApplication })), PersonId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResponseRecord { SurveyResponseId = 55, SurveyId = SurveyId, ApplicationId = OtherLinkApplication, CreatedBy = PersonId });

    private void LinkHasResponses(int count) =>
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                SurveyId, It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { LinkApplication })), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, int> { [LinkApplication] = count });

    // ---- GetInfoAsync ----

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAA")] // 23 characters
    [InlineData("AAAAAAAAAAAAAAAAAAAA+/")] // not base64url
    public async Task GetInfo_MalformedToken_NotFound_WithoutAQuery(string token)
    {
        var result = await _service.GetInfoAsync(token);

        result.IsNotFound.Should().BeTrue();
        _links.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetInfo_UnknownOrDeletedLink_NotFound()
    {
        var result = await _service.GetInfoAsync(ShareLinkTokens.Generate());

        result.IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetInfo_RevokedLink_NotFound()
    {
        _link.IsActive = false;

        (await _service.GetInfoAsync(_token)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetInfo_UnpublishedOrMissingSurvey_NotFound()
    {
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, Name = "Draft", IsActive = false });
        (await _service.GetInfoAsync(_token)).IsNotFound.Should().BeTrue();

        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync((Survey?)null);
        (await _service.GetInfoAsync(_token)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetInfo_OpenLink_NameModeAndState_NoCaptchaKeyForSignedIn()
    {
        var result = await _service.GetInfoAsync(_token);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new ShareLinkInfoDto
        {
            SurveyName = "Event feedback",
            AccessMode = ShareLinkAccessModes.Sso,
            State = ShareLinkStates.Open,
            CaptchaSiteKey = null
        });
        _responses.Verify(
            r => r.CountByApplicationIdsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()),
            Times.Never, "a link without a cap needs no count");
    }

    [Fact]
    public async Task GetInfo_PublicLink_ReportsItsMode()
    {
        _link = Link(ShareLinkAccessModes.Public);

        var info = (await _service.GetInfoAsync(_token)).Value;

        (info.AccessMode, info.CaptchaSiteKey).Should().Be((ShareLinkAccessModes.Public, "site-key-1"));
    }

    [Theory]
    [InlineData(60, null, null, 0, "NotYetOpen")]
    [InlineData(null, -1, null, 0, "Closed")]
    [InlineData(null, 0, null, 0, "Closed")]
    [InlineData(-60, 60, null, 0, "Open")]
    [InlineData(null, null, 3, 3, "Full")]
    [InlineData(null, null, 3, 4, "Full")]
    [InlineData(null, null, 3, 2, "Open")]
    [InlineData(null, -1, 3, 3, "Closed")]
    public async Task GetInfo_State_FromDatesAndCap(int? opensInMinutes, int? closesInMinutes, int? cap, int count, string state)
    {
        _link.OpensAt = opensInMinutes is { } o ? Now.AddMinutes(o) : null;
        _link.ClosesAt = closesInMinutes is { } c ? Now.AddMinutes(c) : null;
        _link.MaxResponses = cap;
        LinkHasResponses(count);

        (await _service.GetInfoAsync(_token)).Value.State.Should().Be(state);
    }

    // ---- OpenSignedInAsync ----

    [Fact]
    public async Task Open_WritesASignedInLaunchForThePerson_WithTheLinksApplication_AndTwoHours()
    {
        var result = await _service.OpenSignedInAsync(_token, PersonId);

        result.IsSuccess.Should().BeTrue();
        _createdLaunch.Should().NotBeNull();
        var launch = _createdLaunch!;
        (launch.Source, launch.SurveyId, launch.ApplicationId, launch.UserId, launch.PersonId, launch.Mode)
            .Should().Be((SurveyLaunchSources.SsoLink, SurveyId, LinkApplication, PersonId, (int?)PersonId, SurveyLaunchModes.Respond));
        (launch.Created, launch.ExpiresAt).Should().Be((Now, Now.AddHours(2)));
        (launch.EventId, launch.SurveyOccurrenceId, launch.PositionId, launch.RoleId, launch.DepartmentId, launch.PrefillJson)
            .Should().Be(((int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (string?)null));
        launch.LaunchKey.Should().NotBeEmpty();
        result.Value.Should().Be(new ShareLinkLaunchDto { LaunchKey = launch.LaunchKey, ExpiresAt = Now.AddHours(2), HasResponse = false });
    }

    [Fact]
    public async Task Open_UsesTheConfiguredLifetime()
    {
        _options.SignedInLaunchLifetime = TimeSpan.FromMinutes(45);

        (await _service.OpenSignedInAsync(_token, PersonId)).Value.ExpiresAt.Should().Be(Now.AddMinutes(45));
    }

    [Fact]
    public async Task Open_PublicLink_NotFound()
    {
        _link = Link(ShareLinkAccessModes.Public);

        (await _service.OpenSignedInAsync(_token, PersonId)).IsNotFound.Should().BeTrue();
        _createdLaunch.Should().BeNull();
    }

    [Fact]
    public async Task Open_UnknownRevokedOrUnpublished_NotFound()
    {
        (await _service.OpenSignedInAsync(ShareLinkTokens.Generate(), PersonId)).IsNotFound.Should().BeTrue();
        (await _service.OpenSignedInAsync("not-a-token", PersonId)).IsNotFound.Should().BeTrue();

        _link.IsActive = false;
        (await _service.OpenSignedInAsync(_token, PersonId)).IsNotFound.Should().BeTrue();

        _link.IsActive = true;
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, IsActive = false });
        (await _service.OpenSignedInAsync(_token, PersonId)).IsNotFound.Should().BeTrue();
        _createdLaunch.Should().BeNull();
    }

    [Fact]
    public async Task Open_QuestionTypeTheLinkCannotServe_ConflictNamingIt()
    {
        _render.Setup(r => r.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyRenderDto>.Success(Render(Question("Text Box", "Name"), Question("Center Drop Down", "Which center?"))));

        var result = await _service.OpenSignedInAsync(_token, PersonId);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Which center?");
        _createdLaunch.Should().BeNull();
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("notyet")]
    [InlineData("full")]
    public async Task Open_NoResponseYet_AndNotOpen_Conflict(string why)
    {
        switch (why)
        {
            case "closed": _link.ClosesAt = Now.AddMinutes(-1); break;
            case "notyet": _link.OpensAt = Now.AddMinutes(1); break;
            default: _link.MaxResponses = 2; LinkHasResponses(2); break;
        }

        var result = await _service.OpenSignedInAsync(_token, PersonId);

        result.IsConflict.Should().BeTrue();
        _createdLaunch.Should().BeNull();
    }

    [Fact]
    public async Task Open_ExistingResponse_OpensEvenWhenClosedOrFull()
    {
        HasResponse();
        _link.ClosesAt = Now.AddMinutes(-1);
        _link.MaxResponses = 1;
        LinkHasResponses(1);

        var result = await _service.OpenSignedInAsync(_token, PersonId);

        result.IsSuccess.Should().BeTrue();
        result.Value.HasResponse.Should().BeTrue();
        _createdLaunch!.ApplicationId.Should().Be(LinkApplication, "the launch carries the link it was opened through");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Open_NoPerson_IsABug(int personId)
    {
        Func<Task> act = () => _service.OpenSignedInAsync(_token, personId);

        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
        _responses.VerifyNoOtherCalls();
    }

    // ---- launch routes ----

    [Fact]
    public async Task LaunchRoutes_UseOnlyThePersonsSignedInLaunches()
    {
        Guid launchKey = Guid.NewGuid();
        var expected = new SurveyLaunchAccess(SurveyLaunchSources.SsoLink, PersonId);
        var body = new SaveSurveyLaunchResponseDto();
        _launches.Setup(l => l.GetFormAsync(expected, launchKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchFormDto>.Success(new SurveyLaunchFormDto { LaunchId = launchKey }));
        _launches.Setup(l => l.SaveResponseAsync(expected, launchKey, body, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchSavedDto>.Success(new SurveyLaunchSavedDto { SurveyResponseId = 3 }));
        _launches.Setup(l => l.GetAssetAsync(expected, launchKey, 4, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetFileDto>.NotFound());

        (await _service.GetSignedInFormAsync(launchKey, PersonId)).Value.LaunchId.Should().Be(launchKey);
        (await _service.SaveSignedInResponseAsync(launchKey, PersonId, body)).Value.SurveyResponseId.Should().Be(3);
        (await _service.GetSignedInAssetAsync(launchKey, PersonId, 4)).IsNotFound.Should().BeTrue();
    }

    // ---- OpenPublicAsync ----

    private const string CaptchaToken = "captcha-token";
    private const string ClientIp = "203.0.113.7";

    private void PublicLink() => _link = Link(ShareLinkAccessModes.Public);

    private void VerifyNothingOpened()
    {
        _launchRows.Verify(r => r.AddAsync(It.IsAny<SurveyLaunchRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        _launches.Verify(l => l.CreateAsync(It.IsAny<SurveyLaunchRecord>(), It.IsAny<SurveyRenderDto>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OpenPublic_VerifiesTheCaptchaFirst_ThenStoresAnUnnamedLaunch_ForThirtyMinutes()
    {
        PublicLink();

        var result = await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp);

        result.IsSuccess.Should().BeTrue();
        _captcha.Verify(c => c.VerifyAsync(CaptchaToken, ClientIp, It.IsAny<CancellationToken>()), Times.Once);
        _calls.Should().Equal("captcha", "store");
        var launch = _storedLaunch!;
        (launch.Source, launch.SurveyId, launch.ApplicationId, launch.UserId, launch.PersonId, launch.Mode)
            .Should().Be((SurveyLaunchSources.PublicLink, SurveyId, LinkApplication, 0, (int?)null, SurveyLaunchModes.Respond));
        (launch.Created, launch.ExpiresAt, launch.ConsumedAt).Should().Be((Now, Now.AddMinutes(30), (DateTime?)null));
        (launch.EventId, launch.SurveyOccurrenceId, launch.PositionId, launch.RoleId, launch.DepartmentId, launch.EntityId, launch.GeoLevelId, launch.PersonEntityId)
            .Should().Be(((int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null));
        (launch.HostTheme, launch.PrefillJson).Should().Be(((string?)null, (string?)null));
        launch.LaunchKey.Should().NotBeEmpty();
        result.Value.Should().Be(new ShareLinkLaunchDto { LaunchKey = launch.LaunchKey, ExpiresAt = Now.AddMinutes(30), HasResponse = false });
        _launches.VerifyNoOtherCalls();
        _responses.Verify(r => r.FindLinkResponseAsync(
            It.IsAny<int>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OpenPublic_UsesTheConfiguredLifetime()
    {
        PublicLink();
        _options.PublicLaunchLifetime = TimeSpan.FromMinutes(10);

        (await _service.OpenPublicAsync(_token, CaptchaToken, null)).Value.ExpiresAt.Should().Be(Now.AddMinutes(10));
    }

    [Fact]
    public async Task OpenPublic_CaptchaFailed_Failure_AndNothingOpened()
    {
        PublicLink();
        _captcha.Setup(c => c.VerifyAsync(CaptchaToken, ClientIp, It.IsAny<CancellationToken>())).ReturnsAsync(CaptchaResult.Failed);

        var result = await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp);

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
        result.ErrorMessage.Should().Be("The CAPTCHA could not be verified. Please try again.");
        VerifyNothingOpened();
    }

    [Fact]
    public async Task OpenPublic_CaptchaServiceDown_ThrowsUnavailable_AndNothingOpened()
    {
        PublicLink();
        _captcha.Setup(c => c.VerifyAsync(CaptchaToken, ClientIp, It.IsAny<CancellationToken>())).ReturnsAsync(CaptchaResult.Unavailable);

        Func<Task> act = () => _service.OpenPublicAsync(_token, CaptchaToken, ClientIp);

        (await act.Should().ThrowAsync<ExternalServiceException>()).Which.Failure.Should().Be(ExternalServiceFailure.Unavailable);
        VerifyNothingOpened();
    }

    [Fact]
    public async Task OpenPublic_SignedInLink_NotFound_WithoutAskingTheCaptcha()
    {
        var result = await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp);

        result.IsNotFound.Should().BeTrue();
        _captcha.VerifyNoOtherCalls();
        VerifyNothingOpened();
    }

    [Fact]
    public async Task OpenPublic_UnknownRevokedOrUnpublished_NotFound_WithoutAskingTheCaptcha()
    {
        PublicLink();
        (await _service.OpenPublicAsync(ShareLinkTokens.Generate(), CaptchaToken, ClientIp)).IsNotFound.Should().BeTrue();
        (await _service.OpenPublicAsync("not-a-token", CaptchaToken, ClientIp)).IsNotFound.Should().BeTrue();

        _link.IsActive = false;
        (await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp)).IsNotFound.Should().BeTrue();

        _link.IsActive = true;
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, IsActive = false });
        (await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp)).IsNotFound.Should().BeTrue();

        _captcha.VerifyNoOtherCalls();
        VerifyNothingOpened();
    }

    [Fact]
    public async Task OpenPublic_QuestionTypeAPublicLinkCannotServe_Conflict_WithoutAskingTheCaptcha()
    {
        PublicLink();
        _render.Setup(r => r.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyRenderDto>.Success(Render(Question("Text Box", "Name"), Question("Pujya Saint Name Drop Down", "Which saint?"))));

        var result = await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Which saint?");
        _captcha.VerifyNoOtherCalls();
        VerifyNothingOpened();
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("notyet")]
    [InlineData("full")]
    public async Task OpenPublic_LinkNotOpen_Conflict_WithoutAskingTheCaptcha(string why)
    {
        PublicLink();
        switch (why)
        {
            case "closed": _link.ClosesAt = Now.AddMinutes(-1); break;
            case "notyet": _link.OpensAt = Now.AddMinutes(1); break;
            default: _link.MaxResponses = 2; LinkHasResponses(2); break;
        }

        var result = await _service.OpenPublicAsync(_token, CaptchaToken, ClientIp);

        result.IsConflict.Should().BeTrue();
        _captcha.VerifyNoOtherCalls();
        VerifyNothingOpened();
    }

    [Fact]
    public async Task OpenSignedIn_PublicLaunchesNeverComeFromIt_AndNoCaptchaIsAsked()
    {
        (await _service.OpenSignedInAsync(_token, PersonId)).IsSuccess.Should().BeTrue();

        _captcha.VerifyNoOtherCalls();
        _createdLaunch!.Source.Should().Be(SurveyLaunchSources.SsoLink);
    }

    [Fact]
    public async Task PublicLaunchRoutes_UseOnlyPublicLaunches()
    {
        Guid launchKey = Guid.NewGuid();
        var expected = new SurveyLaunchAccess(SurveyLaunchSources.PublicLink);
        var body = new SaveSurveyLaunchResponseDto();
        _launches.Setup(l => l.GetFormAsync(expected, launchKey, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchFormDto>.Success(new SurveyLaunchFormDto { LaunchId = launchKey }));
        _launches.Setup(l => l.SaveResponseAsync(expected, launchKey, body, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyLaunchSavedDto>.Success(new SurveyLaunchSavedDto { SurveyResponseId = 3 }));
        _launches.Setup(l => l.GetAssetAsync(expected, launchKey, 4, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetFileDto>.NotFound());

        (await _service.GetPublicFormAsync(launchKey)).Value.LaunchId.Should().Be(launchKey);
        (await _service.SavePublicResponseAsync(launchKey, body)).Value.SurveyResponseId.Should().Be(3);
        (await _service.GetPublicAssetAsync(launchKey, 4)).IsNotFound.Should().BeTrue();
    }
}
