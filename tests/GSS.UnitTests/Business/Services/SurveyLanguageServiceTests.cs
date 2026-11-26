using FluentAssertions;
using GSS.Business.DTOs;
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

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Survey _survey = new() { SurveyId = SurveyId };
    private readonly SurveyLanguageService _service;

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
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyLanguageService(_surveys.Object, unitOfWork.Object, NullLogger<SurveyLanguageService>.Instance);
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

    private void Enabled()
    {
        _survey.EnableMultiLanguage = true;
        _survey.PrimaryLanguageId = English;
        _survey.LanguageMetadata = Stored;
    }

    private void VerifyNoWrite()
    {
        _surveys.Verify(r => r.UpdateLanguagesAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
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
