using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class RegularExpressionServiceTests
{
    private readonly Mock<IRegularExpressionRepository> _repository = new();
    private readonly RegularExpressionService _service;

    public RegularExpressionServiceTests()
    {
        _service = new RegularExpressionService(_repository.Object, NullLogger<RegularExpressionService>.Instance);
        _repository.Setup(r => r.NameExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<RegularExpression>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.AddAsync(It.IsAny<RegularExpression>(), It.IsAny<CancellationToken>()))
            .Callback<RegularExpression, CancellationToken>((e, _) => e.RegularExpressionId = 7)
            .ReturnsAsync((RegularExpression e, CancellationToken _) => e);
    }

    [Fact]
    public async Task CreateAsync_Valid_ReturnsDtoWithTheNewIdentity()
    {
        var result = await _service.CreateAsync(new CreateRegularExpressionDto { Name = "Digits", Pattern = "^\\d+$", ValidationMessage = "Digits only" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new RegularExpressionDto { RegularExpressionId = 7, Name = "Digits", Pattern = "^\\d+$", ValidationMessage = "Digits only" });
    }

    [Fact]
    public async Task CreateAsync_WithTranslations_StoresTheLegacyJson()
    {
        var result = await _service.CreateAsync(new CreateRegularExpressionDto
        {
            Name = "Digits",
            Pattern = "^\\d+$",
            ValidationMessage = "Digits only",
            Translations = new Dictionary<string, RegularExpressionTranslationDto> { ["gu"] = new() { ValidationMessage = "ફક્ત અંકો" } }
        });

        result.Value!.Translations!["gu"].ValidationMessage.Should().Be("ફક્ત અંકો");
        _repository.Verify(r => r.AddAsync(
            It.Is<RegularExpression>(e => e.LanguageMetadata!.Contains("\"ValidationMessage\"", StringComparison.Ordinal)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_NullTranslationsKeepThem_EmptyOnesClearThem()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(() => new RegularExpression
        {
            RegularExpressionId = 5,
            Name = "Digits",
            Pattern = "^\\d+$",
            ValidationMessage = "Digits only",
            LanguageMetadata = "{\"gu\":{\"ValidationMessage\":\"x\"}}"
        });

        var kept = await _service.UpdateAsync(5, new UpdateRegularExpressionDto { ValidationMessage = "Numbers only" });
        kept.Value!.Translations!["gu"].ValidationMessage.Should().Be("x");

        var cleared = await _service.UpdateAsync(5, new UpdateRegularExpressionDto
        {
            Translations = new Dictionary<string, RegularExpressionTranslationDto>()
        });
        cleared.Value!.Translations.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_IsAConflict()
    {
        _repository.Setup(r => r.NameExistsAsync("Digits", 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateAsync(new CreateRegularExpressionDto { Name = "Digits", Pattern = "x", ValidationMessage = "m" });

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.AddAsync(It.IsAny<RegularExpression>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullFields_KeepTheCurrentValues()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegularExpression { RegularExpressionId = 5, Name = "Digits", Pattern = "^\\d+$", ValidationMessage = "old" });

        var result = await _service.UpdateAsync(5, new UpdateRegularExpressionDto { ValidationMessage = "new" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new RegularExpressionDto { RegularExpressionId = 5, Name = "Digits", Pattern = "^\\d+$", ValidationMessage = "new" });
        _repository.Verify(r => r.NameExistsAsync("Digits", 5, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeleteAsync_InUse_IsAConflict()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RegularExpression { RegularExpressionId = 5, Name = "Digits" });
        _repository.Setup(r => r.FindIdsInUseAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([5]);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.DeleteAsync(It.IsAny<RegularExpression>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
