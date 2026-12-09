using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class ResponseServiceTests
{
    private readonly Mock<IResponseRepository> _repository = new();
    private readonly ResponseService _service;

    /// <summary>The surveys that use the responses; tests add to it.</summary>
    private readonly List<SurveyUsage> _usages = [];

    public ResponseServiceTests()
    {
        _service = new ResponseService(_repository.Object, NullLogger<ResponseService>.Instance);
        _repository.Setup(r => r.NameExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => _usages.Where(u => ids.Contains(u.UsedId)).ToList());
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Response { ResponseId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.AddAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()))
            .Callback<Response, CancellationToken>((e, _) => e.ResponseId = 7)
            .ReturnsAsync((Response e, CancellationToken _) => e);
    }

    [Fact]
    public async Task CreateAsync_Valid_ReturnsDtoWithTheNewIdentity()
    {
        var result = await _service.CreateAsync(new CreateResponseDto { Name = "Pulse", DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new ResponseDto { ResponseId = 7, Name = "Pulse", DepartmentId = 30 });
        _repository.Verify(r => r.AddAsync(
            It.Is<Response>(e => e.DepartmentId == 30 && e.Name == "Pulse" && !e.IsDeleted), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_IsAConflict()
    {
        _repository.Setup(r => r.NameExistsAsync("Pulse", 30, 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateAsync(new CreateResponseDto { Name = "Pulse", DepartmentId = 30 });

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.AddAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullName_ChecksTheCurrentNameInTheNewDepartment_ExcludingItself()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Response { ResponseId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.NameExistsAsync("Pulse", 31, 5, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.UpdateAsync(5, new UpdateResponseDto { DepartmentId = 31 });

        result.IsConflict.Should().BeTrue("moving the response to department 31 would duplicate a name there");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullFields_KeepTheCurrentValues()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Response { ResponseId = 5, DepartmentId = 30, Name = "Pulse" });

        var result = await _service.UpdateAsync(5, new UpdateResponseDto { DepartmentId = 31 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new ResponseDto { ResponseId = 5, DepartmentId = 31, Name = "Pulse" });
    }

    [Fact]
    public async Task UpdateAsync_MovingAResponseThatActiveQuestionsOffer_IsAConflict()
    {
        // The questions stay in the old department, and a question offers only its own department's responses.
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.Is<IReadOnlyList<int>>(ids => ids.Contains(5)), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.UpdateAsync(5, new UpdateResponseDto { DepartmentId = 31 });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The Department of a Response that active Questions offer can't be changed.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_RenamingAResponseThatActiveQuestionsOffer_IsSaved()
    {
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.UpdateAsync(5, new UpdateResponseDto { Name = "Pulse rate", DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_WithActiveQuestions_IsAConflict()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Response { ResponseId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.FindIdsWithActiveQuestionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Pulse rate", null)]
    [InlineData("PULSE", null)]
    [InlineData("Pulse ", null)]
    [InlineData(null, 31)]
    public async Task UpdateAsync_NewTextOrDepartmentForAResponseSurveysUse_IsAConflict(string? name, int? departmentId)
    {
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateResponseDto { Name = name, DepartmentId = departmentId });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The name and Department of a Response used by Surveys can't be changed.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Pulse", 30)]
    [InlineData(null, null)]
    public async Task UpdateAsync_TranslationsOfAResponseSurveysUse_AreSaved(string? name, int? departmentId)
    {
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.UpdateAsync(5, new UpdateResponseDto
        {
            Name = name,
            DepartmentId = departmentId,
            Translations = new Dictionary<string, ResponseTranslationDto> { ["gu"] = new() { Name = "નાડી" } }
        });

        result.IsSuccess.Should().BeTrue();
        _repository.Verify(r => r.UpdateAsync(
            It.Is<Response>(e => e.Name == "Pulse" && e.LanguageMetadata != null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_NewTextForAResponseNoSurveyUses_IsSaved()
    {
        var result = await _service.UpdateAsync(5, new UpdateResponseDto { Name = "Pulse rate" });

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_ResponseSurveysUse_IsAConflict_EvenWhenNoQuestionOffersIt()
    {
        _usages.Add(Usage(surveyId: 1, "Health", department: 30));

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Responses used by Surveys can't be deleted.");
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Response>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetSurveysAsync_NamesTheSurveysOfTheDepartments_AndCountsTheRest()
    {
        _usages.AddRange(
        [
            Usage(surveyId: 1, "Health", department: 30, isActive: true),
            Usage(surveyId: 2, "Elsewhere", department: 99)
        ]);

        var result = await _service.GetSurveysAsync(5, [30]);

        result.Surveys.Select(s => (s.SurveyId, s.Name, s.IsActive)).Should().Equal((1, "Health", true));
        result.OtherSurveyCount.Should().Be(1);
    }

    [Fact]
    public async Task GetByDepartmentsAsync_MapsTheRepositoryRows()
    {
        _repository.Setup(r => r.GetByDepartmentsAsync(It.Is<IReadOnlyList<int>>(d => d.SequenceEqual(new[] { 30 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Response { ResponseId = 5, DepartmentId = 30, Name = "Pulse" }]);

        var result = await _service.GetByDepartmentsAsync([30]);

        result.Should().ContainSingle().Which.Should().Be(new ResponseDto { ResponseId = 5, DepartmentId = 30, Name = "Pulse" });
    }

    private static SurveyUsage Usage(int surveyId, string name, int department, bool isActive = false)
    {
        return new SurveyUsage
        {
            UsedId = 5,
            SurveyId = surveyId,
            SurveyName = name,
            DepartmentId = department,
            IsActive = isActive
        };
    }
}
