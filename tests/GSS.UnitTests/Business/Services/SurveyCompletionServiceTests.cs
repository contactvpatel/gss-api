using FluentAssertions;
using GSS.Business.Services;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

/// <summary>
/// Completion delivery: a claimed message is sent once, a failure is retried later with a growing delay, and a message
/// is given up after the configured attempts.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyCompletionServiceTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Application = Guid.NewGuid();

    private readonly Mock<ISurveyCompletionOutboxRepository> _outbox = new();
    private readonly Mock<ISurveyCallbackService> _hook = new();
    private readonly SurveyCompletionService _service;

    public SurveyCompletionServiceTests()
    {
        _service = new SurveyCompletionService(
            _outbox.Object,
            _hook.Object,
            Options.Create(new SurveyCallbackOptions { MaxAttempts = 3 }),
            new ManualTimeProvider(Now),
            NullLogger<SurveyCompletionService>.Instance);
    }

    [Fact]
    public async Task Delivered_IsRecorded()
    {
        Arrange(attempts: 0);

        (await _service.TryDeliverAsync(1, TimeSpan.FromSeconds(5))).Should().BeTrue();

        _hook.Verify(h => h.SendAsync(Application, "{\"x\":1}", It.IsAny<CancellationToken>()), Times.Once);
        _outbox.Verify(o => o.RecordAttemptAsync(1, 1, Now, Now, null, null, CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task NotClaimed_IsNotSent()
    {
        _outbox.Setup(o => o.TryClaimAsync(1, Now, Now + SurveyCompletionService.Lease, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.TryDeliverAsync(1, TimeSpan.FromSeconds(5))).Should().BeFalse();

        _hook.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Failure_IsRetriedLater()
    {
        Arrange(attempts: 1);
        _hook.Setup(h => h.SendAsync(Application, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceException("SurveyCallbackService", ExternalServiceFailure.Failed, "500"));

        (await _service.TryDeliverAsync(1, TimeSpan.FromSeconds(5))).Should().BeFalse();

        _outbox.Verify(o => o.RecordAttemptAsync(1, 2, null, Now + TimeSpan.FromSeconds(60), null, "500", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task LastAttempt_IsGivenUp()
    {
        Arrange(attempts: 2);
        _hook.Setup(h => h.SendAsync(Application, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceException("SurveyCallbackService", ExternalServiceFailure.Timeout, "timeout"));

        (await _service.TryDeliverAsync(1, TimeSpan.FromSeconds(5))).Should().BeFalse();

        _outbox.Verify(o => o.RecordAttemptAsync(1, 3, null, Now, Now, "timeout", CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task NoAnswerInTime_IsRetried()
    {
        Arrange(attempts: 0);
        _hook.Setup(h => h.SendAsync(Application, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<Guid, string, CancellationToken>(async (_, _, ct) => await Task.Delay(Timeout.Infinite, ct));

        (await _service.TryDeliverAsync(1, TimeSpan.FromMilliseconds(20))).Should().BeFalse();

        _outbox.Verify(o => o.RecordAttemptAsync(1, 1, null, Now + TimeSpan.FromSeconds(30), null,
            It.Is<string>(e => e.StartsWith("No answer", StringComparison.Ordinal)), CancellationToken.None), Times.Once);
    }

    [Theory]
    [InlineData(1, 30)]
    [InlineData(2, 60)]
    [InlineData(5, 480)]
    [InlineData(20, 3600)]
    public void Delay_DoublesUpToAnHour(int attempt, int seconds)
    {
        SurveyCompletionService.Delay(attempt).Should().Be(TimeSpan.FromSeconds(seconds));
    }

    private void Arrange(int attempts)
    {
        _outbox.Setup(o => o.TryClaimAsync(1, Now, Now + SurveyCompletionService.Lease, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _outbox.Setup(o => o.GetAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyCompletionMessage
        {
            SurveyCompletionOutboxId = 1,
            SurveyResponseId = 10,
            ApplicationId = Application,
            PayloadJson = "{\"x\":1}",
            Attempts = attempts
        });
    }
}
