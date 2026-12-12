using FluentAssertions;
using GSS.Api.HostedServices;
using GSS.Business.Helpers;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.UnitTests.Common;
using GSS.UnitTests.Common.Fakes;
using GSS.Util.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.HostedServices;

/// <summary>
/// Unit tests for ShareLinkTokenRotationHostedService.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class ShareLinkTokenRotationHostedServiceTests
{
    private const int Batch = ShareLinkTokenRotationHostedService.BatchSize;

    private static readonly string Key1 = Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 1)).ToArray());
    private static readonly string Key2 = Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 50)).ToArray());

    private readonly Dictionary<int, SurveyShareLink> _rows = [];
    private readonly Mock<ISurveyShareLinkRepository> _repository = new();
    private readonly CapturingLogger<ShareLinkTokenRotationHostedService> _logger = new();
    private readonly ShareLinkOptions _options = new() { TokenKeyVersion = 2, TokenKeys = new() { [1] = Key1, [2] = Key2 } };
    private readonly ShareLinkTokenProtector _old;
    private readonly ShareLinkTokenProtector _current;
    private readonly ShareLinkTokenRotationHostedService _service;

    public ShareLinkTokenRotationHostedServiceTests()
    {
        // Key 1 was current once; key 2 is now. Key 0's rows were made with a key that has since been removed.
        _old = Protector(1, new() { [1] = Key1 });
        _current = Protector(2, new() { [1] = Key1, [2] = Key2 });

        _repository.Setup(r => r.GetNeedingRotationAsync(2, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte _, int take, int after, CancellationToken _) =>
                (IReadOnlyList<SurveyShareLink>)_rows.Values
                    .Where(l => l.TokenKeyVersion < 2 && l.SurveyShareLinkId > after)
                    .OrderBy(l => l.SurveyShareLinkId).Take(take).ToList());
        _repository.Setup(r => r.UpdateTokenCipherAsync(It.IsAny<int>(), It.IsAny<byte>(), It.IsAny<byte[]>(), It.IsAny<byte>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int id, byte from, byte[] cipher, byte version, CancellationToken _) =>
            {
                if (_rows[id].TokenKeyVersion != from)
                {
                    return false;
                }

                _rows[id].TokenCipher = cipher;
                _rows[id].TokenKeyVersion = version;
                return true;
            });

        var provider = new ServiceCollection().AddSingleton(_repository.Object).AddSingleton<IShareLinkTokenProtector>(_current).BuildServiceProvider();
        _service = new ShareLinkTokenRotationHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(),
            Mock.Of<IHostApplicationLifetime>(),
            Options.Create(_options),
            new ManualTimeProvider(DateTimeOffset.UtcNow),
            _logger);
    }

    private static ShareLinkTokenProtector Protector(byte version, Dictionary<byte, string> keys) =>
        new(Options.Create(new ShareLinkOptions { TokenKeyVersion = version, TokenKeys = keys }));

    private string AddOldRow(int id)
    {
        byte[] raw = new byte[ShareLinkTokens.RawLength];
        Random.Shared.NextBytes(raw);
        (byte[] cipher, byte version) = _old.Protect(id, raw);
        _rows[id] = new SurveyShareLink { SurveyShareLinkId = id, TokenCipher = cipher, TokenKeyVersion = version };
        return ShareLinkTokens.Encode(raw);
    }

    [Fact]
    public async Task RotateAsync_ReEncryptsOldRowsWithTheCurrentKey_AndTheTokenIsUnchanged()
    {
        string token = AddOldRow(7);
        byte[] before = _rows[7].TokenCipher;

        int rotated = await _service.RotateAsync(CancellationToken.None);

        rotated.Should().Be(1);
        _rows[7].TokenKeyVersion.Should().Be(2);
        _rows[7].TokenCipher.Should().NotEqual(before);
        _current.Reveal(7, _rows[7].TokenCipher, _rows[7].TokenKeyVersion).Should().Be(token);
    }

    [Fact]
    public async Task RotateAsync_SkipsRowsWhoseKeyWasRemoved_AndStillRotatesTheRest()
    {
        AddOldRow(1);
        _rows[1].TokenKeyVersion = 0;
        string token = AddOldRow(2);

        int rotated = await _service.RotateAsync(CancellationToken.None);

        rotated.Should().Be(1);
        _rows[1].TokenKeyVersion.Should().Be(0);
        _current.Reveal(2, _rows[2].TokenCipher, _rows[2].TokenKeyVersion).Should().Be(token);
        _repository.Verify(r => r.UpdateTokenCipherAsync(1, It.IsAny<byte>(), It.IsAny<byte[]>(), It.IsAny<byte>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RotateAsync_KeepsGoingUntilNoRowsRemain_EvenWithUnopenableRowsInEveryBatch()
    {
        for (int id = 1; id <= Batch; id++)
        {
            AddOldRow(id);
            _rows[id].TokenKeyVersion = 0;
        }

        AddOldRow(Batch + 1);

        int rotated = await _service.RotateAsync(CancellationToken.None);

        rotated.Should().Be(1);
        _rows[Batch + 1].TokenKeyVersion.Should().Be(2);
    }

    [Fact]
    public async Task RotateAsync_RowsOnARemovedKey_LogOneWarningForTheVersionWithTheCount()
    {
        for (int id = 1; id <= 3; id++)
        {
            AddOldRow(id);
            _rows[id].TokenKeyVersion = 0;
        }

        await _service.RotateAsync(CancellationToken.None);

        var warning = _logger.Entries.Should().ContainSingle(e => e.EventId == 2213).Subject;
        warning.Level.Should().Be(LogLevel.Warning);
        warning.Message.Should().StartWith("3 share links").And.Contain("key version 0");
        _logger.Entries.Should().NotContain(e => e.EventId == 2212, because: "one warning per version, not one per row");
    }

    [Fact]
    public async Task RotateAsync_WithEveryKeyConfigured_LogsNoMissingKeyWarning()
    {
        AddOldRow(1);

        await _service.RotateAsync(CancellationToken.None);

        _logger.Entries.Should().NotContain(e => e.EventId == 2213);
    }

    [Fact]
    public async Task RotateAsync_WhenAnotherPodRotatedTheRowFirst_CountsNothingAndDoesNotFail()
    {
        AddOldRow(1);
        // The row is read as version 1; before the update lands another pod moves it to version 2.
        _repository.Setup(r => r.GetNeedingRotationAsync(2, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((byte _, int _, int after, CancellationToken _) =>
            {
                var read = _rows.Values.Where(l => l.SurveyShareLinkId > after).Select(l => new SurveyShareLink
                {
                    SurveyShareLinkId = l.SurveyShareLinkId,
                    TokenCipher = l.TokenCipher,
                    TokenKeyVersion = l.TokenKeyVersion
                }).ToList();
                _rows[1].TokenKeyVersion = 2;
                return (IReadOnlyList<SurveyShareLink>)read;
            });

        int rotated = await _service.RotateAsync(CancellationToken.None);

        rotated.Should().Be(0);
        _logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task RotateAsync_WithNothingToRotate_ReadsOnce()
    {
        int rotated = await _service.RotateAsync(CancellationToken.None);

        rotated.Should().Be(0);
        _repository.Verify(r => r.GetNeedingRotationAsync(2, Batch, 0, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RotateAsync_WithACancelledToken_Throws()
    {
        AddOldRow(1);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        Func<Task> act = () => _service.RotateAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _rows[1].TokenKeyVersion.Should().Be(1);
    }

    [Fact]
    public async Task RunPassAsync_NeverThrows_WhenThePassFails()
    {
        _repository.Setup(r => r.GetNeedingRotationAsync(It.IsAny<byte>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database down"));

        Func<Task> act = () => _service.RunPassAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
    }
}
