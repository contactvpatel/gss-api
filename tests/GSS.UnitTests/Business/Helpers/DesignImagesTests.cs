using System.Text;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class DesignImagesTests
{
    public static TheoryData<string, byte[], string, int, int> Images => new()
    {
        { "png", TestImages.Png(1200, 300), "image/png", 1200, 300 },
        { "jpeg", TestImages.Jpeg(800, 600), "image/jpeg", 800, 600 },
        { "webp lossy", TestImages.Webp("VP8 ", 640, 160), "image/webp", 640, 160 },
        { "webp lossless", TestImages.Webp("VP8L", 4000, 1000), "image/webp", 4000, 1000 },
        { "webp extended", TestImages.Webp("VP8X", 1600, 400), "image/webp", 1600, 400 }
    };

    [Theory]
    [MemberData(nameof(Images))]
    public void Check_ReadsTheTypeAndSize_FromTheBytes(string format, byte[] bytes, string contentType, int width, int height)
    {
        DesignImages.Check(bytes, out var info).Should().BeNull(format);
        info.Should().Be(new DesignImages.ImageInfo(contentType, width, height));
    }

    [Fact]
    public void Check_RejectsWhatIsNotAPngJpegOrWebp()
    {
        const string notAnImage = "The file is not a PNG, JPEG or WebP image.";
        DesignImages.Check(Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"><script/></svg>"), out var info)
            .Should().Be(notAnImage);
        info.Should().BeNull();
        DesignImages.Check("GIF89a\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0\0"u8.ToArray(), out _).Should().Be(notAnImage);
        DesignImages.Check(TestImages.Png(10, 10)[..20], out _).Should().Be(notAnImage);
        DesignImages.Check([0xFF, 0xD8, 0xFF, 0xDA, 0, 2], out _).Should().Be(notAnImage);
    }

    [Fact]
    public void Check_RejectsAnEmptyOrTooLargeFile()
    {
        DesignImages.Check([], out _).Should().Be("The file is empty.");
        byte[] large = new byte[DesignImages.MaxBytes + 1];
        TestImages.Png(10, 10).CopyTo(large, 0);
        DesignImages.Check(large, out _).Should().Be("The image is larger than 2 MB.");
    }

    [Theory]
    [InlineData(4001, 100)]
    [InlineData(100, 4001)]
    [InlineData(0, 100)]
    public void Check_RejectsAnImageOutsideTheSizeLimits(int width, int height)
    {
        DesignImages.Check(TestImages.Png(width, height), out var info)
            .Should().Be($"The image is {width} × {height} pixels; the largest is 4000 × 4000.");
        info.Should().BeNull();
    }
}
