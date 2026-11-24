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
public class ResponseServiceTests
{
    private readonly Mock<IResponseRepository> _repository = new();
    private readonly ResponseService _service;

    public ResponseServiceTests()
    {
        _service = new ResponseService(_repository.Object, NullLogger<ResponseService>.Instance);
        _repository.Setup(r => r.NameExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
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

    [Fact]
    public async Task GetByDepartmentsAsync_MapsTheRepositoryRows()
    {
        _repository.Setup(r => r.GetByDepartmentsAsync(It.Is<IReadOnlyList<int>>(d => d.SequenceEqual(new[] { 30 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Response { ResponseId = 5, DepartmentId = 30, Name = "Pulse" }]);

        var result = await _service.GetByDepartmentsAsync([30]);

        result.Should().ContainSingle().Which.Should().Be(new ResponseDto { ResponseId = 5, DepartmentId = 30, Name = "Pulse" });
    }
}
