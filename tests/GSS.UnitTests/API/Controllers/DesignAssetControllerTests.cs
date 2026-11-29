using FluentAssertions;
using GSS.Api.Authorization;
using GSS.Api.Controllers;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.Controllers;

/// <summary>Department scoping, file checks and caching of the design image endpoints.</summary>
[Trait("Category", TestCategories.Unit)]
public class DesignAssetControllerTests
{
    private readonly Mock<IDesignAssetService> _service = new();
    private readonly Mock<IDepartmentAccessScopeProvider> _scopeProvider = new();
    private readonly DesignAssetController _controller;

    public DesignAssetControllerTests()
    {
        _controller = new DesignAssetController(_service.Object, _scopeProvider.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentAccessScope([30], [40]));
    }

    [Fact]
    public async Task Upload_OutsideTheScope_Is404_AndWithoutAFile_Is400_WithoutCallingTheService()
    {
        (await _controller.Upload(31, File([1]), CancellationToken.None)).Result.Should().BeOfType<NotFoundObjectResult>();
        (await _controller.Upload(30, null, CancellationToken.None)).Result.Should().BeOfType<BadRequestObjectResult>();
        (await _controller.Upload(30, File([]), CancellationToken.None)).Result.Should().BeOfType<BadRequestObjectResult>();
        (await _controller.Upload(30, File(new byte[(2 * 1024 * 1024) + 1]), CancellationToken.None))
            .Result.Should().BeOfType<BadRequestObjectResult>();
        _service.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Upload_PassesTheBytes_AndIs201()
    {
        byte[] png = TestImages.Png(4, 1);
        _service.Setup(s => s.UploadAsync(40, png, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetDto>.Success(new DesignAssetDto { DesignAssetId = 8 }));

        var result = await _controller.Upload(40, File(png), CancellationToken.None);

        result.Result.Should().BeOfType<CreatedAtActionResult>().Which.RouteValues!["id"].Should().Be(8);
    }

    [Fact]
    public async Task Upload_NotAnImage_Is400()
    {
        _service.Setup(s => s.UploadAsync(30, It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetDto>.Failure("The file is not a PNG, JPEG or WebP image."));

        (await _controller.Upload(30, File([1, 2]), CancellationToken.None)).Result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task Download_IsTheFile_TaggedByItsHash_AndCachedPrivately()
    {
        _service.Setup(s => s.GetFileAsync(3, new[] { 30, 40 }, It.IsAny<CancellationToken>())).ReturnsAsync(
            Result<DesignAssetFileDto>.Success(new DesignAssetFileDto { ContentType = "image/png", Sha256 = "abc", Content = [1, 2] }));

        var result = await _controller.Download(3, CancellationToken.None);

        var file = result.Should().BeOfType<FileContentResult>().Subject;
        (file.ContentType, file.EntityTag!.Tag.Value).Should().Be(("image/png", "\"abc\""));
        file.FileContents.Should().Equal(1, 2);
        _controller.Response.Headers.CacheControl.ToString().Should().Be("private, max-age=31536000, immutable");
    }

    [Fact]
    public async Task Download_MissingOrUnseen_Is404_WithoutCaching()
    {
        _service.Setup(s => s.GetFileAsync(3, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DesignAssetFileDto>.NotFound());

        (await _controller.Download(3, CancellationToken.None)).Should().BeOfType<NotFoundObjectResult>();
        _controller.Response.Headers.CacheControl.Should().BeEmpty();
    }

    [Fact]
    public async Task EveryAction_WithoutAScope_Is403()
    {
        _scopeProvider.Setup(v => v.GetScopeAsync(It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DepartmentAccessScope?)null);

        (await _controller.Upload(30, File([1]), CancellationToken.None)).Result
            .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        (await _controller.Download(3, CancellationToken.None))
            .Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        _service.VerifyNoOtherCalls();
    }

    private static FormFile File(byte[] bytes)
    {
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "banner.png");
    }
}
