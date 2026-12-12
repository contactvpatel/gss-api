using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

/// <summary>
/// The launch service's share-link paths (signed-in saves under the per-person lock, the person's response on the
/// form, the link and publish checks), and that other launches keep their own lookup and host callback.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyLaunchServiceTests
{
    private const int SurveyId = 12;
    private const int PersonId = 900;
    private const int QuestionId = 101;
    private const int AnonymityNo = 1;
    private const int AnonymityYes = 2;
    private const int AnonymityOptional = 3;
    private static readonly DateTime Now = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid FirstLink = Guid.Parse("0E6D1C70-1D7B-4B8E-A0C4-6F6A3F7B0001");
    private static readonly Guid SecondLink = Guid.Parse("0E6D1C70-1D7B-4B8E-A0C4-6F6A3F7B0002");
    private static readonly Guid LaunchKey = Guid.Parse("C1A0C5B6-9C1D-4F0E-8C9B-000000000001");
    private static readonly SurveyLaunchAccess SignedIn = new(SurveyLaunchSources.SsoLink, PersonId);

    private readonly Mock<ISurveyRenderService> _render = new();
    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyExternalOptionsService> _external = new();
    private readonly Mock<ISurveyCompletionService> _completion = new();
    private readonly Mock<IDesignAssetService> _assets = new();
    private readonly Mock<ISurveyLaunchRepository> _launches = new();
    private readonly Mock<ISurveyResponseRepository> _responses = new();
    private readonly Mock<ISurveyShareLinkRepository> _links = new();
    private readonly Mock<ISurveyCompletionOutboxRepository> _outbox = new();
    private readonly Mock<ISurveyCallbackService> _callbacks = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly SurveyLaunchService _service;
    private readonly List<string> _calls = [];
    private readonly List<string> _locks = [];

    private SurveyLaunchRecord _launch;
    private SurveyShareLink? _link;
    private bool _published = true;
    private int _anonymity = AnonymityNo;
    private SurveyResponseRecord? _existing;
    private SurveyResponseRecord? _added;
    private SurveyResponseRecord? _updated;

    public SurveyLaunchServiceTests()
    {
        _launch = SignedInLaunch(SecondLink);
        _link = SsoLink(SecondLink);

        _launches.Setup(r => r.GetActiveAsync(LaunchKey, Now, It.IsAny<CancellationToken>())).ReturnsAsync(() => _launch);
        _links.Setup(r => r.GetByApplicationIdAsync(SecondLink, It.IsAny<CancellationToken>())).ReturnsAsync(() => _link);
        _links.Setup(r => r.GetSsoApplicationIdsAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync([FirstLink, SecondLink]);
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<SurveyDto>.Success(new SurveyDto
            {
                SurveyId = SurveyId,
                DepartmentId = 30,
                IsActive = _published,
                SurveyAnonymousTypeId = _anonymity
            }));
        _surveys.Setup(s => s.GetLookupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyLookupsDto
        {
            AnonymousTypes =
            [
                new SurveyCodeDto { CodeId = AnonymityNo, Name = "No" },
                new SurveyCodeDto { CodeId = AnonymityYes, Name = "Yes" },
                new SurveyCodeDto { CodeId = AnonymityOptional, Name = "Optional" }
            ]
        });
        _render.Setup(r => r.GetAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyRenderDto>.Success(new SurveyRenderDto
        {
            SurveyId = SurveyId,
            Questions = [new SurveyQuestionDto { QuestionId = QuestionId, Name = "Name", QuestionTypeName = "Text Box" }]
        }));
        _external.Setup(e => e.GetAsync(It.IsAny<IReadOnlyList<SurveyQuestionDto>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, IReadOnlyList<SurveyExternalOptionDto>>());

        _unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("begin")).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("commit")).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("rollback")).Returns(Task.CompletedTask);

        _responses.Setup(r => r.LockResourceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((string name, CancellationToken _) =>
            {
                _calls.Add("lock");
                _locks.Add(name);
            })
            .Returns(Task.CompletedTask);
        _responses.Setup(r => r.FindLinkResponseAsync(
                SurveyId, It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { FirstLink, SecondLink })), PersonId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("find"))
            .ReturnsAsync(() => _existing);
        _responses.Setup(r => r.CountByApplicationIdsAsync(SurveyId, It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _responses.Setup(r => r.AddAsync(It.IsAny<SurveyResponseRecord>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("insert"))
            .ReturnsAsync((SurveyResponseRecord response, CancellationToken _) =>
            {
                response.SurveyResponseId = 77;
                return _added = response;
            });
        _responses.Setup(r => r.UpdateAsync(It.IsAny<SurveyResponseRecord>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyResponseRecord response, CancellationToken _) =>
            {
                _calls.Add("update");
                _updated = response;
            })
            .Returns(Task.CompletedTask);
        _responses.Setup(r => r.GetAnswersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        _service = new SurveyLaunchService(
            _render.Object,
            _surveys.Object,
            _external.Object,
            _completion.Object,
            _assets.Object,
            _launches.Object,
            _responses.Object,
            _links.Object,
            _outbox.Object,
            _callbacks.Object,
            _unitOfWork.Object,
            Options.Create(new SurveyCallbackOptions()),
            new ManualTimeProvider(new DateTimeOffset(Now)),
            NullLogger<SurveyLaunchService>.Instance);
    }

    private static SurveyLaunchRecord SignedInLaunch(Guid application) => new()
    {
        SurveyLaunchId = 3,
        LaunchKey = LaunchKey,
        Source = SurveyLaunchSources.SsoLink,
        SurveyId = SurveyId,
        ApplicationId = application,
        UserId = PersonId,
        PersonId = PersonId,
        Mode = SurveyLaunchModes.Respond,
        Created = Now.AddMinutes(-5),
        ExpiresAt = Now.AddHours(1)
    };

    private static SurveyShareLink SsoLink(Guid application) => new()
    {
        SurveyShareLinkId = 8,
        SurveyId = SurveyId,
        ApplicationId = application,
        AccessMode = ShareLinkAccessModes.Sso,
        IsActive = true
    };

    private static SaveSurveyLaunchResponseDto Answers(bool anonymous = false) => new()
    {
        Answers = [new SurveyLaunchAnswerDto { QuestionId = QuestionId, Value = "Asha" }],
        Anonymous = anonymous
    };

    private SurveyResponseRecord ExistingThroughFirstLink() => _existing = new SurveyResponseRecord
    {
        SurveyResponseId = 55,
        SurveyId = SurveyId,
        ApplicationId = FirstLink,
        PersonId = PersonId,
        CreatedBy = PersonId,
        LastUpdatedBy = PersonId
    };

    private void VerifyNoHostCallback()
    {
        _callbacks.Verify(c => c.IsConfigured(It.IsAny<Guid>()), Times.Never);
        _outbox.Verify(o => o.AddAsync(It.IsAny<SurveyCompletionMessage>(), It.IsAny<CancellationToken>()), Times.Never);
        _completion.VerifyNoOtherCalls();
    }

    // ---- signed-in saves ----

    [Fact]
    public async Task SignedInSave_FirstSave_InsertsWithTheLaunchsLink_UnderThePersonsLock()
    {
        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SurveyLaunchSavedDto
        {
            SurveyResponseId = 77,
            Created = true,
            Saved = Now,
            Completion = SurveyCompletionStates.None
        });
        _locks.Should().Equal($"share-link-response:{SurveyId}:{PersonId}");
        _calls.Should().Equal("begin", "lock", "find", "insert", "commit");
        _added!.ApplicationId.Should().Be(SecondLink);
        (_added.CreatedBy, _added.LastUpdatedBy, _added.PersonId).Should().Be((PersonId, PersonId, (int?)PersonId));
        (_added.EventId, _added.SurveyOccurrenceId, _added.GeoLevelId, _added.EntityId, _added.DepartmentId, _added.RoleId, _added.PositionId)
            .Should().Be(((int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null));
        _responses.Verify(r => r.LockAsync(It.IsAny<SurveyResponseLookup>(), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.FindAsync(It.IsAny<SurveyResponseLookup>(), It.IsAny<CancellationToken>()), Times.Never);
        VerifyNoHostCallback();
    }

    [Fact]
    public async Task SignedInSave_ResponseMadeThroughAnotherLink_IsUpdated_AndKeepsItsApplication()
    {
        ExistingThroughFirstLink();

        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        (result.Value.SurveyResponseId, result.Value.Created).Should().Be((55, false));
        _responses.Verify(r => r.AddAsync(It.IsAny<SurveyResponseRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        _updated!.ApplicationId.Should().Be(FirstLink, "the response stays counted under the link that first collected it");
        (_updated.LastUpdated, _updated.LastUpdatedBy).Should().Be((Now, PersonId));
        _calls.Should().Equal("begin", "lock", "find", "update", "commit");
        VerifyNoHostCallback();
    }

    [Theory]
    [InlineData(AnonymityNo, false, PersonId)]
    [InlineData(AnonymityNo, true, PersonId)]
    [InlineData(AnonymityYes, false, null)]
    [InlineData(AnonymityOptional, true, null)]
    [InlineData(AnonymityOptional, false, PersonId)]
    public async Task SignedInSave_StoredPerson_FollowsTheAnonymityTable(int anonymity, bool ticked, int? storedPerson)
    {
        _anonymity = anonymity;

        await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers(ticked));
        (_added!.PersonId, _added.CreatedBy, _added.LastUpdatedBy).Should().Be((storedPerson, PersonId, PersonId));

        ExistingThroughFirstLink();
        await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers(ticked));
        (_updated!.PersonId, _updated.CreatedBy, _updated.LastUpdatedBy).Should().Be((storedPerson, PersonId, PersonId));
    }

    [Fact]
    public async Task SignedInSave_SurveyUnpublished_Conflict_AndNothingIsWritten()
    {
        _published = false;

        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task SignedInSave_LinkRevokedDeletedOrOfTheOtherMode_NotFound()
    {
        _link!.IsActive = false;
        (await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers())).IsNotFound.Should().BeTrue();

        _link = null;
        (await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers())).IsNotFound.Should().BeTrue();

        _link = SsoLink(SecondLink);
        _link.AccessMode = ShareLinkAccessModes.Public;
        (await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers())).IsNotFound.Should().BeTrue();
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task SignedInSave_AnotherPersonsLaunch_NotFound()
    {
        var result = await _service.SaveResponseAsync(new SurveyLaunchAccess(SurveyLaunchSources.SsoLink, PersonId + 1), LaunchKey, Answers());

        result.IsNotFound.Should().BeTrue();
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task SignedInSave_LaunchWithoutAPerson_NotFound_NeverMatchingPublicResponses()
    {
        _launch = SignedInLaunch(SecondLink);
        _launch.UserId = 0;

        var result = await _service.SaveResponseAsync(new SurveyLaunchAccess(SurveyLaunchSources.SsoLink), LaunchKey, Answers());

        result.IsNotFound.Should().BeTrue();
        _responses.Verify(r => r.FindLinkResponseAsync(
            It.IsAny<int>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SignedInSave_NewResponse_OnAClosedLink_Conflict_AndRolledBack()
    {
        _link!.ClosesAt = Now.AddMinutes(-1);

        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        _calls.Should().Equal("begin", "lock", "find", "rollback");
    }

    [Fact]
    public async Task SignedInSave_NewResponse_OnACappedLink_CountsUnderTheLinksLock_AndFullIsConflict()
    {
        _link!.MaxResponses = 2;
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                SurveyId, It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { SecondLink })), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("count"))
            .ReturnsAsync(new Dictionary<Guid, int> { [SecondLink] = 2 });

        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        _locks.Should().Equal($"share-link-response:{SurveyId}:{PersonId}", "share-link-cap:8");
        _calls.Should().Equal("begin", "lock", "find", "lock", "count", "rollback");
    }

    [Fact]
    public async Task SignedInSave_ExistingResponse_OnAClosedOrFullLink_StillSaves()
    {
        ExistingThroughFirstLink();
        _link!.ClosesAt = Now.AddMinutes(-1);
        _link.MaxResponses = 1;

        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        result.IsSuccess.Should().BeTrue();
        _locks.Should().Equal($"share-link-response:{SurveyId}:{PersonId}");
    }

    // ---- signed-in form and images ----

    [Fact]
    public async Task SignedInForm_ShowsThePersonsResponse_FoundThroughAnyOfTheSurveysLinks()
    {
        ExistingThroughFirstLink();
        _responses.Setup(r => r.GetAnswersAsync(55, It.IsAny<CancellationToken>())).ReturnsAsync(
            [new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 1, SurveyResponseId = 55, QuestionId = QuestionId, Value = "Asha" }]);

        var form = await _service.GetFormAsync(SignedIn, LaunchKey);

        form.IsSuccess.Should().BeTrue();
        form.Value.SurveyResponseId.Should().Be(55);
        form.Value.Answers.Select(a => (a.QuestionId, a.Value)).Should().Equal((QuestionId, "Asha"));
        _responses.Verify(r => r.FindAsync(It.IsAny<SurveyResponseLookup>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SignedInForm_AndImages_SurveyUnpublishedOrLinkRevoked_NotFound()
    {
        _published = false;
        (await _service.GetFormAsync(SignedIn, LaunchKey)).IsNotFound.Should().BeTrue();
        (await _service.GetAssetAsync(SignedIn, LaunchKey, 5)).IsNotFound.Should().BeTrue();

        _published = true;
        _link!.IsActive = false;
        (await _service.GetFormAsync(SignedIn, LaunchKey)).IsNotFound.Should().BeTrue();
        (await _service.GetAssetAsync(SignedIn, LaunchKey, 5)).IsNotFound.Should().BeTrue();
        _assets.VerifyNoOtherCalls();
    }

    // ---- other launches keep their behavior ----

    [Fact]
    public async Task LegacySave_KeepsItsLookupLock_AndAsksForTheHostCallback_WithoutLinks()
    {
        _launch = new SurveyLaunchRecord
        {
            LaunchKey = LaunchKey,
            Source = SurveyLaunchSources.LegacyUrl,
            SurveyId = SurveyId,
            ApplicationId = FirstLink,
            UserId = 11,
            EventId = 55,
            Mode = SurveyLaunchModes.Respond,
            ExpiresAt = Now.AddHours(1)
        };

        var result = await _service.SaveResponseAsync(new SurveyLaunchAccess(SurveyLaunchSources.LegacyUrl), LaunchKey, Answers());

        result.IsSuccess.Should().BeTrue();
        _responses.Verify(r => r.LockAsync(
            It.Is<SurveyResponseLookup>(l => l.EventId == 55 && l.ApplicationId == FirstLink), It.IsAny<CancellationToken>()), Times.Once);
        _responses.Verify(r => r.LockResourceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _callbacks.Verify(c => c.IsConfigured(FirstLink), Times.Once);
        _links.VerifyNoOtherCalls();
        (_added!.EventId, _added.CreatedBy).Should().Be(((int?)55, 11));
    }

    // ---- public saves ----

    private static readonly Guid PublicApp = Guid.Parse("0E6D1C70-1D7B-4B8E-A0C4-6F6A3F7B0003");
    private static readonly SurveyLaunchAccess Public = new(SurveyLaunchSources.PublicLink);

    private bool _consumable = true;

    private void PublicLaunch(int? cap = null)
    {
        _launch = new SurveyLaunchRecord
        {
            SurveyLaunchId = 4,
            LaunchKey = LaunchKey,
            Source = SurveyLaunchSources.PublicLink,
            SurveyId = SurveyId,
            ApplicationId = PublicApp,
            UserId = 0,
            Mode = SurveyLaunchModes.Respond,
            Created = Now.AddMinutes(-5),
            ExpiresAt = Now.AddMinutes(25)
        };
        _link = new SurveyShareLink
        {
            SurveyShareLinkId = 9,
            SurveyId = SurveyId,
            ApplicationId = PublicApp,
            AccessMode = ShareLinkAccessModes.Public,
            MaxResponses = cap,
            IsActive = true
        };
        _links.Setup(r => r.GetByApplicationIdAsync(PublicApp, It.IsAny<CancellationToken>())).ReturnsAsync(() => _link);
        _launches.Setup(r => r.TryConsumeAsync(LaunchKey, Now, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("consume"))
            .ReturnsAsync(() => _consumable);
    }

    private void PublicLinkHasResponses(int count) =>
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                SurveyId, It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { PublicApp })), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("count"))
            .ReturnsAsync(new Dictionary<Guid, int> { [PublicApp] = count });

    private void VerifyNothingSaved()
    {
        _responses.Verify(r => r.AddAsync(It.IsAny<SurveyResponseRecord>(), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.SaveAnswersAsync(
            It.IsAny<IReadOnlyList<SurveyResponseAnswerRecord>>(), It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    /// <summary>
    /// No response lock: a public save never looks a response up, and the per-survey lock a launch without an event
    /// would take is the same for every save of the survey, queueing a whole crowd behind one lock.
    /// </summary>
    [Fact]
    public async Task PublicSave_Uncapped_TakesNoLock_ConsumesTheLaunch_AndInsertsAnUnnamedResponse_InOneTransaction()
    {
        PublicLaunch();

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsSuccess.Should().BeTrue();
        (result.Value.SurveyResponseId, result.Value.Created, result.Value.Completion).Should().Be((77, true, SurveyCompletionStates.None));
        _calls.Should().Equal("begin", "consume", "insert", "commit");
        _locks.Should().BeEmpty();
        _responses.Verify(r => r.LockAsync(It.IsAny<SurveyResponseLookup>(), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.LockResourceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.FindAsync(It.IsAny<SurveyResponseLookup>(), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.FindLinkResponseAsync(
            It.IsAny<int>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        _responses.Verify(r => r.CountByApplicationIdsAsync(It.IsAny<int>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()), Times.Never);
        _added!.ApplicationId.Should().Be(PublicApp);
        (_added.CreatedBy, _added.LastUpdatedBy, _added.PersonId).Should().Be((0, 0, (int?)null));
        (_added.EventId, _added.SurveyOccurrenceId, _added.GeoLevelId, _added.EntityId, _added.DepartmentId, _added.RoleId, _added.PositionId, _added.PersonEntityId)
            .Should().Be(((int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null, (int?)null));
        _responses.Verify(r => r.SaveAnswersAsync(It.IsAny<IReadOnlyList<SurveyResponseAnswerRecord>>(), 0, Now, It.IsAny<CancellationToken>()), Times.Once);
        VerifyNoHostCallback();
    }

    [Fact]
    public async Task PublicSave_LaunchAlreadyUsed_Conflict_AndNothingIsWritten()
    {
        PublicLaunch();
        _consumable = false;

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Contain("already");
        _calls.Should().Equal("begin", "consume", "rollback");
        VerifyNothingSaved();
    }

    [Fact]
    public async Task PublicSave_LaunchMarkedUsed_Conflict_BeforeAnyTransaction()
    {
        PublicLaunch();
        _launch.ConsumedAt = Now.AddMinutes(-1);

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        _calls.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task PublicSave_CappedLink_CountsUnderTheLinksLock_BeforeConsuming()
    {
        PublicLaunch(cap: 5);
        PublicLinkHasResponses(4);

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsSuccess.Should().BeTrue();
        _locks.Should().Equal("share-link-cap:9");
        _calls.Should().Equal("begin", "consume", "lock", "count", "insert", "commit");
    }

    [Fact]
    public async Task PublicSave_CappedLinkFull_Conflict_AndTheLaunchStaysUnused()
    {
        PublicLaunch(cap: 5);
        PublicLinkHasResponses(5);

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        _calls.Should().Equal("begin", "consume", "lock", "count", "rollback");
        VerifyNothingSaved();
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("notyet")]
    public async Task PublicSave_LinkNoLongerOpen_Conflict_AndTheLaunchStaysUnused(string why)
    {
        PublicLaunch();
        if (why == "closed")
        {
            _link!.ClosesAt = Now;
        }
        else
        {
            _link!.OpensAt = Now.AddMinutes(1);
        }

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsConflict.Should().BeTrue();
        _calls.Should().BeEmpty(because: "the dates are checked before a transaction starts");
        VerifyNothingSaved();
    }

    [Fact]
    public async Task PublicSave_LinkRevokedOrDeleted_NotFound_AndSurveyUnpublished_Conflict()
    {
        PublicLaunch();
        _link!.IsActive = false;
        (await _service.SaveResponseAsync(Public, LaunchKey, Answers())).IsNotFound.Should().BeTrue();

        _link = null;
        (await _service.SaveResponseAsync(Public, LaunchKey, Answers())).IsNotFound.Should().BeTrue();

        PublicLaunch();
        _published = false;
        (await _service.SaveResponseAsync(Public, LaunchKey, Answers())).IsConflict.Should().BeTrue();
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task PublicAndSignedInLaunches_AreServedOnlyByTheirOwnRoutes()
    {
        PublicLaunch();
        (await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers())).IsNotFound.Should().BeTrue();
        (await _service.GetFormAsync(SignedIn, LaunchKey)).IsNotFound.Should().BeTrue();
        (await _service.GetAssetAsync(SignedIn, LaunchKey, 5)).IsNotFound.Should().BeTrue();

        _launch = SignedInLaunch(SecondLink);
        _link = SsoLink(SecondLink);
        (await _service.SaveResponseAsync(Public, LaunchKey, Answers())).IsNotFound.Should().BeTrue();
        (await _service.GetFormAsync(Public, LaunchKey)).IsNotFound.Should().BeTrue();
        (await _service.GetAssetAsync(Public, LaunchKey, 5)).IsNotFound.Should().BeTrue();
        _calls.Should().BeEmpty();
    }

    // ---- share link answer rules (blank submissions, option IDs, blocking questions) ----

    private void RenderWith(params SurveyQuestionDto[] questions) =>
        _render.Setup(r => r.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyRenderDto>.Success(new SurveyRenderDto { SurveyId = SurveyId, Questions = questions }));

    private static SurveyQuestionDto TextQuestion(int id, bool mandatory = false) =>
        new() { QuestionId = id, Name = $"Q{id}", QuestionTypeName = "Text Box", IsMandatory = mandatory };

    private static SaveSurveyLaunchResponseDto Blank() => new() { Answers = [] };

    [Fact]
    public async Task PublicSave_WithNoAnswers_IsRefused_AndConsumesNoSlotOrLaunch()
    {
        PublicLaunch(cap: 5);
        PublicLinkHasResponses(0);

        var blank = await _service.SaveResponseAsync(Public, LaunchKey, Blank());
        var whitespace = await _service.SaveResponseAsync(Public, LaunchKey, new SaveSurveyLaunchResponseDto
        {
            Answers = [new SurveyLaunchAnswerDto { QuestionId = QuestionId, Value = "   " }]
        });

        blank.IsSuccess.Should().BeFalse();
        blank.IsFailure.Should().BeTrue();
        blank.ErrorMessage.Should().Be(ShareLinkAnswerRules.NoAnswerMessage);
        whitespace.IsFailure.Should().BeTrue();
        _calls.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task SignedInSave_WithNoAnswers_IsRefused()
    {
        var result = await _service.SaveResponseAsync(SignedIn, LaunchKey, Blank());

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be(ShareLinkAnswerRules.NoAnswerMessage);
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task PublicSave_WithARequiredQuestionUnanswered_IsRefusedNamingIt()
    {
        PublicLaunch();
        RenderWith(TextQuestion(QuestionId), TextQuestion(102, mandatory: true));

        var result = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Q102");
        _calls.Should().BeEmpty();
    }

    [Fact]
    public async Task PublicSave_ForATypedQuestion_WithAnOptionId_IsRefused()
    {
        PublicLaunch();

        var result = await _service.SaveResponseAsync(Public, LaunchKey, new SaveSurveyLaunchResponseDto
        {
            Answers = [new SurveyLaunchAnswerDto { QuestionId = QuestionId, ResponseId = 999_999, Value = "Asha" }]
        });

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be($"Question {QuestionId} takes no option.");
        _calls.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task LegacySave_WithNoAnswers_KeepsItsBehavior_AndSaves()
    {
        _launch = new SurveyLaunchRecord
        {
            LaunchKey = LaunchKey,
            Source = SurveyLaunchSources.LegacyUrl,
            SurveyId = SurveyId,
            ApplicationId = FirstLink,
            UserId = 11,
            EventId = 55,
            Mode = SurveyLaunchModes.Respond,
            ExpiresAt = Now.AddHours(1)
        };
        RenderWith(TextQuestion(QuestionId, mandatory: true));

        var result = await _service.SaveResponseAsync(new SurveyLaunchAccess(SurveyLaunchSources.LegacyUrl), LaunchKey, Blank());

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Save_WhenAQuestionNowBlocksTheLink_IsConflict_ForPublicAndSignedIn()
    {
        PublicLaunch();
        RenderWith(TextQuestion(QuestionId), new SurveyQuestionDto
        {
            QuestionId = 102,
            Name = "Centre",
            QuestionTypeName = SurveyExternalOptionsService.CenterDropDown
        });
        var publicResult = await _service.SaveResponseAsync(Public, LaunchKey, Answers());

        _launch = SignedInLaunch(SecondLink);
        _link = SsoLink(SecondLink);
        var signedIn = await _service.SaveResponseAsync(SignedIn, LaunchKey, Answers());

        publicResult.IsConflict.Should().BeTrue();
        publicResult.ErrorMessage.Should().Contain("Centre").And.Contain("can't be answered through this link");
        signedIn.IsConflict.Should().BeTrue();
        signedIn.ErrorMessage.Should().Contain("Centre");
        _calls.Should().BeEmpty();
        VerifyNothingSaved();
    }

    [Fact]
    public async Task PublicForm_OfAnAlreadyUsedLaunch_IsNotFound_ButItsImagesAreStillServed()
    {
        PublicLaunch();
        _launch.ConsumedAt = Now.AddMinutes(-1);
        _assets.Setup(a => a.GetFileAsync(5, (IReadOnlyList<int>)It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetFileDto>.Success(new DesignAssetFileDto()));

        (await _service.GetFormAsync(Public, LaunchKey)).IsNotFound.Should().BeTrue();
        (await _service.GetAssetAsync(Public, LaunchKey, 5)).IsSuccess.Should().BeTrue();
        _assets.Verify(a => a.GetFileAsync(5, (IReadOnlyList<int>)It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PublicAsset_OfAUsedLaunch_StillNeedsAnActiveLink()
    {
        PublicLaunch();
        _launch.ConsumedAt = Now.AddMinutes(-1);
        _link!.IsActive = false;

        (await _service.GetAssetAsync(Public, LaunchKey, 5)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task PublicForm_ShowsNoResponse()
    {
        PublicLaunch();

        var form = await _service.GetFormAsync(Public, LaunchKey);

        form.IsSuccess.Should().BeTrue();
        (form.Value.SurveyResponseId, form.Value.Answers.Count).Should().Be(((int?)null, 0));
        _responses.Verify(r => r.FindAsync(It.IsAny<SurveyResponseLookup>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
