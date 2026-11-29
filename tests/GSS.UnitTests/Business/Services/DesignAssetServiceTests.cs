using System.Security.Cryptography;
using FluentAssertions;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class DesignAssetServiceTests
{
    private const int Department = 30;

    private readonly Mock<IDesignAssetRepository> _assets = new();
    private readonly DesignAssetService _service;
    private DesignAsset? _added;

    public DesignAssetServiceTests()
    {
        _assets.Setup(r => r.AddAsync(It.IsAny<DesignAsset>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DesignAsset asset, CancellationToken _) =>
            {
                asset.DesignAssetId = 8;
                return _added = asset;
            });
        _service = new DesignAssetService(_assets.Object, NullLogger<DesignAssetService>.Instance);
    }

    [Fact]
    public async Task UploadAsync_NewImage_IsStoredWithItsHashAndSize()
    {
        byte[] png = TestImages.Png(1200, 300);

        var result = await _service.UploadAsync(Department, png);

        result.IsSuccess.Should().BeTrue();
        (result.Value.DesignAssetId, result.Value.ContentType, result.Value.Width, result.Value.Height, result.Value.ByteLength)
            .Should().Be((8, "image/png", 1200, 300, png.Length));
        _added!.Sha256.Should().Be(Convert.ToHexStringLower(SHA256.HashData(png)));
        (_added.DepartmentId, _added.Content).Should().Be((Department, png));
    }

    [Fact]
    public async Task UploadAsync_SameBytesAgain_ReturnsTheStoredImage()
    {
        byte[] png = TestImages.Png(10, 10);
        string hash = Convert.ToHexStringLower(SHA256.HashData(png));
        _assets.Setup(r => r.GetByHashAsync(Department, hash, It.IsAny<CancellationToken>())).ReturnsAsync(
            new DesignAsset { DesignAssetId = 3, DepartmentId = Department, ContentType = "image/png", Width = 10, Height = 10 });

        (await _service.UploadAsync(Department, png)).Value.DesignAssetId.Should().Be(3);
        _added.Should().BeNull();
    }

    [Fact]
    public async Task UploadAsync_NotAnImage_IsFailure()
    {
        var result = await _service.UploadAsync(Department, "<svg/>"u8.ToArray());

        result.ErrorMessage.Should().Be("The file is not a PNG, JPEG or WebP image.");
        _added.Should().BeNull();
    }

    [Fact]
    public async Task GetFileAsync_IsTheBytes_OnlyInTheDepartments()
    {
        _assets.Setup(r => r.GetWithContentAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(
            new DesignAsset { DesignAssetId = 3, DepartmentId = Department, ContentType = "image/webp", Sha256 = "ab", Content = [1, 2] });

        var file = (await _service.GetFileAsync(3, [Department])).Value;

        (file.ContentType, file.Sha256).Should().Be(("image/webp", "ab"));
        file.Content.Should().Equal(1, 2);
        (await _service.GetFileAsync(3, [31])).IsNotFound.Should().BeTrue();
        (await _service.GetFileAsync(4, [Department])).IsNotFound.Should().BeTrue();
    }
}
