using System.Security.Cryptography;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyShareLinkServiceTests
{
    private const int SurveyId = 12;
    private static readonly DateTime Start = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyQuestionService> _questions = new();
    private readonly Mock<ISurveyShareLinkRepository> _links = new();
    private readonly Mock<ISurveyResponseRepository> _responses = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly ShareLinkOptions _options;
    private readonly ShareLinkTokenProtector _protector;
    private readonly SurveyShareLinkService _service;
    private readonly List<string> _calls = [];

    private SurveyShareLink? _added;
    private (int Id, byte[] Cipher, byte Version)? _cipherWritten;
    private SurveyShareLink? _updated;
    private SurveyShareLink? _deleted;

    public SurveyShareLinkServiceTests()
    {
        _options = new ShareLinkOptions
        {
            TokenKeyVersion = 1,
            UiBaseUrl = "https://gss.example.org/",
            TokenKeys = { [1] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)) }
        };
        _protector = new ShareLinkTokenProtector(Options.Create(_options));

        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, IsActive = true });
        _questions.Setup(q => q.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success([Question("Text", "Name")]));
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                It.IsAny<int>(), It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _unitOfWork.Setup(u => u.BeginTransactionAsync(It.IsAny<System.Data.IsolationLevel>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("begin")).Returns(Task.CompletedTask);
        _unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("commit")).Returns(Task.CompletedTask);
        _links.Setup(r => r.AddAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("insert"))
            .ReturnsAsync((SurveyShareLink link, CancellationToken _) =>
            {
                link.SurveyShareLinkId = 7;
                return _added = link;
            });
        _links.Setup(r => r.UpdateTokenCipherAsync(
                It.IsAny<int>(), It.IsAny<byte>(), It.IsAny<byte[]>(), It.IsAny<byte>(), It.IsAny<CancellationToken>()))
            .Callback((int id, byte _, byte[] cipher, byte version, CancellationToken _) =>
            {
                _calls.Add("cipher");
                _cipherWritten = (id, cipher, version);
            })
            .ReturnsAsync(true);
        _links.Setup(r => r.UpdateAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyShareLink link, CancellationToken _) => _updated = link)
            .ReturnsAsync(true);
        _links.Setup(r => r.DeleteAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyShareLink link, CancellationToken _) => _deleted = link)
            .Returns(Task.CompletedTask);

        _service = new SurveyShareLinkService(
            _surveys.Object, _questions.Object, _links.Object, _responses.Object, _protector,
            Options.Create(_options), _unitOfWork.Object, NullLogger<SurveyShareLinkService>.Instance);
    }

    private static SurveyQuestionDto Question(string type, string name) => new() { QuestionTypeName = type, Name = name };

    private static CreateSurveyShareLinkDto NewDto(string mode = ShareLinkAccessModes.Sso) =>
        new() { AccessMode = mode, Label = "Hall poster" };

    private void SurveyHasQuestions(params SurveyQuestionDto[] questions) =>
        _questions.Setup(q => q.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success(questions));

    private SurveyShareLink StoredLink(int id = 7, int surveyId = SurveyId, string mode = ShareLinkAccessModes.Sso)
    {
        byte[] raw = RandomNumberGenerator.GetBytes(16);
        var (cipher, version) = _protector.Protect(id, raw);
        var link = new SurveyShareLink
        {
            SurveyShareLinkId = id,
            SurveyId = surveyId,
            ApplicationId = Guid.NewGuid(),
            TokenHash = ShareLinkTokens.Hash(raw),
            TokenCipher = cipher,
            TokenKeyVersion = version,
            AccessMode = mode,
            Label = "Old",
            IsActive = true
        };
        _links.Setup(r => r.GetByIdAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(link);
        return link;
    }

    [Fact]
    public async Task Create_SurveyMissing_NotFound()
    {
        _surveys.Setup(r => r.GetByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync((Survey?)null);

        var result = await _service.CreateAsync(99, NewDto());

        result.IsNotFound.Should().BeTrue();
        _links.Verify(r => r.AddAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_UnpublishedSurvey_Conflict()
    {
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Survey { SurveyId = SurveyId, IsActive = false });

        var result = await _service.CreateAsync(SurveyId, NewDto());

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Publish");
        _links.Verify(r => r.AddAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task Create_ClosesNotAfterOpens_Failure(int minutes)
    {
        var result = await _service.CreateAsync(
            SurveyId, NewDto() with { OpensAt = Start, ClosesAt = Start.AddMinutes(minutes) });

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
        _links.Verify(r => r.AddAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_UnknownMode_Failure()
    {
        var result = await _service.CreateAsync(SurveyId, NewDto("Anyone"));

        result.IsFailure.Should().BeTrue();
        result.IsConflict.Should().BeFalse();
    }

    [Theory]
    [InlineData(ShareLinkAccessModes.Sso, "Region Drop Down")]
    [InlineData(ShareLinkAccessModes.Public, "KathaSevak Drop Down")]
    [InlineData(ShareLinkAccessModes.Public, "Pujya Saint Name Drop Down")]
    public async Task Create_BlockedQuestionType_ConflictNamingTheQuestion(string mode, string type)
    {
        SurveyHasQuestions(Question("Text", "Name"), Question(type, "Which center?"));

        var result = await _service.CreateAsync(SurveyId, NewDto(mode));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Which center?").And.NotContain("Name,");
        _links.Verify(r => r.AddAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Create_PujyaSaintOnPublicLink_SaysItWouldPublishTheList_NotThatItNeedsAPosition()
    {
        SurveyHasQuestions(Question("Pujya Saint Name Drop Down", "Saint"));

        var result = await _service.CreateAsync(SurveyId, NewDto(ShareLinkAccessModes.Public));

        result.ErrorMessage.Should().Contain("publish an MIS list").And.Be(
            ShareLinkQuestionRules.ConflictMessage(["Saint"], ShareLinkAccessModes.Public));
    }

    [Fact]
    public async Task Create_PujyaSaintOnSignedInLink_IsAllowed()
    {
        SurveyHasQuestions(Question("Pujya Saint Name Drop Down", "Saint"));

        (await _service.CreateAsync(SurveyId, NewDto(ShareLinkAccessModes.Sso))).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Create_StoresHashAndCipherNeverThePlainToken_AndReturnsNoUrl()
    {
        var result = await _service.CreateAsync(
            SurveyId, NewDto(ShareLinkAccessModes.Public) with { MaxResponses = 50, ClosesAt = Start.AddDays(2) });

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.ShareLinkId.Should().Be(7);
        dto.AccessMode.Should().Be(ShareLinkAccessModes.Public);
        dto.Label.Should().Be("Hall poster");
        dto.MaxResponses.Should().Be(50);
        dto.ResponseCount.Should().Be(0);
        dto.IsActive.Should().BeTrue();
        // The create response is stored by [Idempotent] for 24 hours, so it must not hold the token: the URL is read from the list.
        dto.Url.Should().BeNull();
        string token = _protector.Reveal(7, _cipherWritten!.Value.Cipher, 1)!;
        ShareLinkTokens.TryParse(token, out byte[] raw).Should().BeTrue();

        _added.Should().NotBeNull();
        _added!.SurveyId.Should().Be(SurveyId);
        _added.AccessMode.Should().Be(ShareLinkAccessModes.Public);
        _added.ApplicationId.Should().NotBe(Guid.Empty);
        _added.IsActive.Should().BeTrue();
        _added.TokenHash.Should().Equal(ShareLinkTokens.Hash(raw));
        _added.TokenHash.Should().NotEqual(raw);

        _cipherWritten.Should().NotBeNull();
        _cipherWritten!.Value.Id.Should().Be(7);
        _cipherWritten.Value.Version.Should().Be(1);
        _protector.Reveal(7, _cipherWritten.Value.Cipher, 1).Should().Be(token);
        _cipherWritten.Value.Cipher.Should().NotEqual(raw);
    }

    [Fact]
    public async Task Create_InsertsThenWritesTheCipher_InsideOneCommittedTransaction()
    {
        await _service.CreateAsync(SurveyId, NewDto());

        _calls.Should().Equal("begin", "insert", "cipher", "commit");
    }

    [Fact]
    public async Task Create_TwiceGivesDifferentTokensAndApplicationIds()
    {
        await _service.CreateAsync(SurveyId, NewDto());
        var firstEntity = _added!;
        string? first = _protector.Reveal(7, _cipherWritten!.Value.Cipher, 1);
        await _service.CreateAsync(SurveyId, NewDto());
        string? second = _protector.Reveal(7, _cipherWritten!.Value.Cipher, 1);

        first.Should().NotBe(second);
        firstEntity.ApplicationId.Should().NotBe(_added!.ApplicationId);
    }

    [Fact]
    public async Task List_ShowsDecryptedUrlsAndResponseCounts()
    {
        var one = StoredLink(1);
        var two = StoredLink(2, mode: ShareLinkAccessModes.Public);
        _links.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync([one, two]);
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                SurveyId, It.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { one.ApplicationId, two.ApplicationId })),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, int> { [two.ApplicationId] = 4 });

        var result = await _service.ListAsync(SurveyId);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(l => l.ShareLinkId).Should().Equal(1, 2);
        result.Value.Select(l => l.ResponseCount).Should().Equal(0, 4);
        result.Value[0].Url.Should().Be($"https://gss.example.org/f/{_protector.Reveal(1, one.TokenCipher, one.TokenKeyVersion)}");
        result.Value[1].AccessMode.Should().Be(ShareLinkAccessModes.Public);
    }

    [Fact]
    public async Task List_NoLinks_IsEmpty_WithoutCounting()
    {
        _links.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        var result = await _service.ListAsync(SurveyId);

        result.Value.Should().BeEmpty();
        _responses.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task List_KeyGone_UrlIsNull_ButTheLinkIsListed()
    {
        var link = StoredLink(1);
        link.TokenKeyVersion = 9;
        _links.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync([link]);
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                SurveyId, It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _service.ListAsync(SurveyId);

        result.Value.Should().ContainSingle().Which.Url.Should().BeNull();
    }

    [Fact]
    public async Task List_SurveyMissing_NotFound()
    {
        _surveys.Setup(r => r.GetByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync((Survey?)null);

        (await _service.ListAsync(99)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task Update_ChangesEditableFields_NeverTheModeOrToken()
    {
        var link = StoredLink();
        byte[] hash = link.TokenHash;
        byte[] cipher = link.TokenCipher;
        _responses.Setup(r => r.CountByApplicationIdsAsync(
                SurveyId, It.IsAny<IReadOnlyList<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, int> { [link.ApplicationId] = 3 });

        var result = await _service.UpdateAsync(SurveyId, 7, new UpdateSurveyShareLinkDto
        {
            Label = "Renamed",
            OpensAt = Start,
            ClosesAt = Start.AddDays(1),
            MaxResponses = 9,
            IsActive = false
        });

        result.IsSuccess.Should().BeTrue();
        _updated.Should().BeSameAs(link);
        link.Label.Should().Be("Renamed");
        link.OpensAt.Should().Be(Start);
        link.ClosesAt.Should().Be(Start.AddDays(1));
        link.MaxResponses.Should().Be(9);
        link.IsActive.Should().BeFalse();
        link.AccessMode.Should().Be(ShareLinkAccessModes.Sso);
        link.TokenHash.Should().Equal(hash);
        link.TokenCipher.Should().Equal(cipher);
        result.Value.ResponseCount.Should().Be(3);
        result.Value.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Update_NullDatesAndCap_ClearTheStoredValues()
    {
        var link = StoredLink();
        link.OpensAt = Start;
        link.ClosesAt = Start.AddDays(1);
        link.MaxResponses = 5;

        var result = await _service.UpdateAsync(
            SurveyId, 7, new UpdateSurveyShareLinkDto { Label = "Open ended", IsActive = true });

        result.IsSuccess.Should().BeTrue();
        link.OpensAt.Should().BeNull();
        link.ClosesAt.Should().BeNull();
        link.MaxResponses.Should().BeNull();
        result.Value.OpensAt.Should().BeNull();
        result.Value.ClosesAt.Should().BeNull();
        result.Value.MaxResponses.Should().BeNull();
    }

    [Theory]
    [InlineData("opens")]
    [InlineData("closes")]
    [InlineData("cap")]
    public async Task Update_ClearingOneValue_LeavesTheOthers(string cleared)
    {
        var link = StoredLink();
        link.OpensAt = Start;
        link.ClosesAt = Start.AddDays(1);
        link.MaxResponses = 5;

        await _service.UpdateAsync(SurveyId, 7, new UpdateSurveyShareLinkDto
        {
            Label = "x",
            IsActive = true,
            OpensAt = cleared == "opens" ? null : Start,
            ClosesAt = cleared == "closes" ? null : Start.AddDays(1),
            MaxResponses = cleared == "cap" ? null : 5
        });

        (link.OpensAt is null).Should().Be(cleared == "opens");
        (link.ClosesAt is null).Should().Be(cleared == "closes");
        (link.MaxResponses is null).Should().Be(cleared == "cap");
    }

    [Fact]
    public async Task Update_DatesAreCheckedAsSubmitted_NotAgainstTheStoredOnes()
    {
        var link = StoredLink();
        link.OpensAt = Start.AddDays(10);

        // The stored start is after this end, but the request replaces the start with nothing.
        var ok = await _service.UpdateAsync(
            SurveyId, 7, new UpdateSurveyShareLinkDto { Label = "x", IsActive = true, ClosesAt = Start });
        var bad = await _service.UpdateAsync(
            SurveyId, 7, new UpdateSurveyShareLinkDto { Label = "x", IsActive = true, OpensAt = Start, ClosesAt = Start });

        ok.IsSuccess.Should().BeTrue();
        bad.IsFailure.Should().BeTrue();
    }

    [Fact]
    public async Task Url_IsNull_WhenTheUiBaseUrlIsBlank()
    {
        _options.UiBaseUrl = "";
        var link = StoredLink(1);
        _links.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync([link]);

        (await _service.CreateAsync(SurveyId, NewDto())).Value.Url.Should().BeNull();
        (await _service.ListAsync(SurveyId)).Value.Should().ContainSingle().Which.Url.Should().BeNull();
    }

    [Fact]
    public async Task Update_OtherSurveysLinkOrMissing_NotFound()
    {
        StoredLink(7, surveyId: 99);
        _links.Setup(r => r.GetByIdAsync(8, It.IsAny<CancellationToken>())).ReturnsAsync((SurveyShareLink?)null);

        (await _service.UpdateAsync(SurveyId, 7, new UpdateSurveyShareLinkDto { Label = "x", IsActive = true })).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(SurveyId, 8, new UpdateSurveyShareLinkDto { Label = "x", IsActive = true })).IsNotFound.Should().BeTrue();
        _updated.Should().BeNull();
    }

    [Fact]
    public async Task Update_RowDeletedMeanwhile_NotFound()
    {
        StoredLink();
        _links.Setup(r => r.UpdateAsync(It.IsAny<SurveyShareLink>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.UpdateAsync(SurveyId, 7, new UpdateSurveyShareLinkDto { Label = "x", IsActive = true })).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_SoftDeletesTheLink()
    {
        var link = StoredLink();

        var result = await _service.DeleteAsync(SurveyId, 7);

        result.IsSuccess.Should().BeTrue();
        _deleted.Should().BeSameAs(link);
    }

    [Fact]
    public async Task Delete_OtherSurveysLinkOrMissing_NotFound()
    {
        StoredLink(7, surveyId: 99);
        _links.Setup(r => r.GetByIdAsync(8, It.IsAny<CancellationToken>())).ReturnsAsync((SurveyShareLink?)null);

        (await _service.DeleteAsync(SurveyId, 7)).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(SurveyId, 8)).IsNotFound.Should().BeTrue();
        _deleted.Should().BeNull();
    }
}
