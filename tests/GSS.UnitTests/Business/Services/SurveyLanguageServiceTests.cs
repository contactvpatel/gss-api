using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyLanguageServiceTests
{
    private const int SurveyId = 5;
    private const int English = 64;
    private const int Gujarati = 65;
    private const string Stored = """{"gu":{"Name":"n","Description":"d"}}""";

    private const string StoredPage =
        """{"heading":"Thanks","message":"Done.","picture":"none","showClose":false,"translations":{"gu":{"heading":"આભાર","message":"સંદેશ"}}}""";

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyDesignRepository> _designs = new();
    private readonly Survey _survey = new() { SurveyId = SurveyId };
    private readonly SurveyLanguageService _service;

    private SurveyDesign? _stored;
    private SurveyDesign? _added;
    private SurveyDesign? _updated;

    public SurveyLanguageServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _surveys.Setup(r => r.UpdateLanguagesAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyCode { GroupName = "PrimaryLanguageId", CodeId = English, Name = "English" },
            new SurveyCode { GroupName = "PrimaryLanguageId", CodeId = Gujarati, Name = "Gujarati" },
            new SurveyCode { GroupName = "ActionId", CodeId = 30, Name = "Show" }
        ]);
        _designs.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _stored);
        _designs.Setup(r => r.AddAsync(It.IsAny<SurveyDesign>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyDesign design, CancellationToken _) => _added = design);
        _designs.Setup(r => r.UpdateAsync(It.IsAny<SurveyDesign>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyDesign design, CancellationToken _) => _updated = design)
            .ReturnsAsync(true);
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyLanguageService(
            _surveys.Object, _designs.Object, unitOfWork.Object, NullLogger<SurveyLanguageService>.Instance);
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(404, Off())).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task GetAsync_ReturnsTheSettingsAndTranslations()
    {
        Enabled();

        var languages = (await _service.GetAsync(SurveyId)).Value;

        languages.EnableMultiLanguage.Should().BeTrue();
        languages.PrimaryLanguageId.Should().Be(English);
        languages.Translations["gu"].Name.Should().Be("n");
        languages.ThankYouTranslations.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_GivesTheLanguageItOpensIn_GujaratiOnlyWhenThatIsThePrimary()
    {
        Enabled();
        (await _service.GetAsync(SurveyId)).Value.PrimaryLanguage.Should().Be("en");

        _survey.PrimaryLanguageId = Gujarati;
        (await _service.GetAsync(SurveyId)).Value.PrimaryLanguage.Should().Be("gu");

        _survey.PrimaryLanguageId = 999;
        (await _service.GetAsync(SurveyId)).Value.PrimaryLanguage.Should().Be("en");
    }

    [Fact]
    public async Task GetAsync_SingleLanguage_OpensInEnglish_WithoutReadingTheCodes()
    {
        (await _service.GetAsync(SurveyId)).Value.PrimaryLanguage.Should().Be("en");
        _surveys.Verify(r => r.GetCodesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_ReturnsTheThankYouPagesTranslations()
    {
        Enabled();
        _stored = new SurveyDesign { SurveyDesignId = 12, SurveyId = SurveyId, ThankYouJson = StoredPage };

        var languages = (await _service.GetAsync(SurveyId)).Value;

        languages.ThankYouTranslations.Should().ContainSingle()
            .Which.Value.Should().Be(new SurveyThankYouTranslationDto { Heading = "આભાર", Message = "સંદેશ" });
    }

    [Fact]
    public async Task UpdateAsync_LocksBeforeReading()
    {
        List<string> calls = [];
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("read")).ReturnsAsync(_survey);

        await _service.UpdateAsync(SurveyId, Off());

        calls.Should().Equal("lock", "read");
    }

    [Fact]
    public async Task UpdateAsync_SwitchingOn_StoresLanguageAndTranslations()
    {
        var result = await _service.UpdateAsync(SurveyId, On(Gujarati, "n", "d"));

        result.Value.Should().Be(SurveyId);
        _surveys.Verify(r => r.UpdateLanguagesAsync(
            It.Is<Survey>(s => s.EnableMultiLanguage && s.PrimaryLanguageId == Gujarati && s.LanguageMetadata == Stored),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_SwitchingOff_ClearsLanguageAndTranslations()
    {
        Enabled();

        await _service.UpdateAsync(SurveyId, On(Gujarati, "ignored", "ignored") with { EnableMultiLanguage = false });

        _surveys.Verify(r => r.UpdateLanguagesAsync(
            It.Is<Survey>(s => !s.EnableMultiLanguage && s.PrimaryLanguageId == null && s.LanguageMetadata == "{}"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_Unchanged_WritesNothing()
    {
        Enabled();

        (await _service.UpdateAsync(SurveyId, On(English, "n", "d"))).IsSuccess.Should().BeTrue();

        VerifyNoWrite();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    public async Task UpdateAsync_StillOff_WritesNothing(string? stored)
    {
        _survey.LanguageMetadata = stored;

        (await _service.UpdateAsync(SurveyId, Off())).IsSuccess.Should().BeTrue();

        VerifyNoWrite();
    }

    [Theory]
    [InlineData(999)]
    [InlineData(30)]
    public async Task UpdateAsync_NewUnknownLanguage_Fails(int language)
    {
        var result = await _service.UpdateAsync(SurveyId, On(language, "n", "d"));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be($"Language {language} does not exist.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task UpdateAsync_UnchangedRetiredLanguage_Succeeds()
    {
        Enabled();
        _survey.PrimaryLanguageId = 999;

        var result = await _service.UpdateAsync(SurveyId, On(999, "new", "d"));

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_SurveyDeletedMeanwhile_IsNotFound()
    {
        _surveys.Setup(r => r.UpdateLanguagesAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.UpdateAsync(SurveyId, On(English, "n", "d"))).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_ThankYouTranslations_AreStoredInTheDesign_KeepingTheRestOfThePage()
    {
        Enabled();
        _stored = new SurveyDesign { SurveyDesignId = 12, SurveyId = SurveyId, SurveyThemeId = 4, ThankYouJson = StoredPage };

        (await _service.UpdateAsync(SurveyId, On(English, "n", "d") with { ThankYouTranslations = ThankYou("નવો આભાર", "") }))
            .IsSuccess.Should().BeTrue();

        (_updated!.SurveyDesignId, _updated.SurveyThemeId).Should().Be((12, (int?)4));
        var page = SurveyThankYou.Parse(_updated.ThankYouJson);
        (page.Heading, page.Message, page.Picture, page.ShowClose).Should().Be(("Thanks", "Done.", "none", false));
        page.Translations["gu"].Should().Be(new SurveyThankYouTranslationDto { Heading = "નવો આભાર", Message = string.Empty });
        VerifyNoSurveyWrite();
    }

    [Fact]
    public async Task UpdateAsync_ThankYouTranslations_WithoutADesign_AddTheDefaultDesign()
    {
        await _service.UpdateAsync(SurveyId, On(English, "n", "d") with { ThankYouTranslations = ThankYou("આભાર", "સંદેશ") });

        (_added!.SurveyId, _added.SurveyThemeId, _added.OverridesJson).Should().Be((SurveyId, (int?)null, "{}"));
        var page = SurveyThankYou.Parse(_added.ThankYouJson);
        page.Should().BeEquivalentTo(SurveyThankYou.Default, o => o.Excluding(p => p.Translations));
        page.Translations["gu"].Heading.Should().Be("આભાર");
    }

    [Fact]
    public async Task UpdateAsync_NoThankYouTranslations_WithoutADesign_AddsNone()
    {
        await _service.UpdateAsync(SurveyId, On(English, "n", "d") with { ThankYouTranslations = ThankYou() });

        VerifyNoDesignWrite();
    }

    [Fact]
    public async Task UpdateAsync_ThankYouTranslationsLeftOut_KeepsThem()
    {
        Enabled();
        _stored = new SurveyDesign { SurveyDesignId = 12, SurveyId = SurveyId, ThankYouJson = StoredPage };

        await _service.UpdateAsync(SurveyId, On(Gujarati, "n", "d"));

        VerifyNoDesignWrite();
    }

    [Fact]
    public async Task UpdateAsync_SameThankYouTranslations_WritesNothing()
    {
        Enabled();
        _stored = new SurveyDesign { SurveyDesignId = 12, SurveyId = SurveyId, ThankYouJson = StoredPage };

        await _service.UpdateAsync(SurveyId, On(English, "n", "d") with { ThankYouTranslations = ThankYou("આભાર", "સંદેશ") });

        VerifyNoWrite();
    }

    [Fact]
    public async Task UpdateAsync_SwitchingOff_ClearsTheThankYouTranslations()
    {
        Enabled();
        _stored = new SurveyDesign { SurveyDesignId = 12, SurveyId = SurveyId, ThankYouJson = StoredPage };

        await _service.UpdateAsync(SurveyId, Off() with { ThankYouTranslations = ThankYou("ignored", "ignored") });

        var page = SurveyThankYou.Parse(_updated!.ThankYouJson);
        (page.Heading, page.Translations.Count).Should().Be(("Thanks", 0));
    }

    [Fact]
    public async Task UpdateAsync_SwitchingOff_WithoutADesign_AddsNone()
    {
        Enabled();

        await _service.UpdateAsync(SurveyId, Off());

        VerifyNoDesignWrite();
    }

    private void Enabled()
    {
        _survey.EnableMultiLanguage = true;
        _survey.PrimaryLanguageId = English;
        _survey.LanguageMetadata = Stored;
    }

    private void VerifyNoWrite()
    {
        VerifyNoSurveyWrite();
        VerifyNoDesignWrite();
    }

    private void VerifyNoSurveyWrite()
    {
        _surveys.Verify(r => r.UpdateLanguagesAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void VerifyNoDesignWrite()
    {
        (_added, _updated).Should().Be(((SurveyDesign?)null, (SurveyDesign?)null));
    }

    private static Dictionary<string, SurveyThankYouTranslationDto> ThankYou()
    {
        return [];
    }

    private static Dictionary<string, SurveyThankYouTranslationDto> ThankYou(string heading, string message)
    {
        return new() { ["gu"] = new() { Heading = heading, Message = message } };
    }

    private static UpdateSurveyLanguagesDto Off()
    {
        return new UpdateSurveyLanguagesDto { EnableMultiLanguage = false };
    }

    private static UpdateSurveyLanguagesDto On(int primaryLanguageId, string name, string description)
    {
        return new UpdateSurveyLanguagesDto
        {
            EnableMultiLanguage = true,
            PrimaryLanguageId = primaryLanguageId,
            Translations = new Dictionary<string, SurveyTranslationDto>
            {
                ["gu"] = new() { Name = name, Description = description }
            }
        };
    }
}
