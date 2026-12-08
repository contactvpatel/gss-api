using GSS.Api.HostedServices;
using GSS.Business.Services.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace GSS.UnitTests.API.HostedServices;

[Trait("Category", TestCategories.Unit)]
public class SurveyResponseExportHostedServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly Mock<ISurveyResponseExportService> _exports = new();
    private readonly ManualTimeProvider _time = new(Now);
    private readonly SurveyResponseExportHostedService _service;

    public SurveyResponseExportHostedServiceTests()
    {
        var provider = new ServiceCollection().AddScoped(_ => _exports.Object).BuildServiceProvider();
        _service = new SurveyResponseExportHostedService(
            provider.GetRequiredService<IServiceScopeFactory>(), _time, Mock.Of<ILogger<SurveyResponseExportHostedService>>());
    }

    [Fact]
    public async Task RunOnce_BuildsADueExport_EveryRun()
    {
        await _service.RunOnceAsync(CancellationToken.None);
        await _service.RunOnceAsync(CancellationToken.None);

        _exports.Verify(e => e.RunDueAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task RunOnce_DeletesExpiredExports_OnceAnHour()
    {
        await _service.RunOnceAsync(CancellationToken.None);
        _time.UtcNow += TimeSpan.FromMinutes(59);
        await _service.RunOnceAsync(CancellationToken.None);
        _exports.Verify(e => e.DeleteExpiredAsync(It.IsAny<CancellationToken>()), Times.Once);

        _time.UtcNow += TimeSpan.FromMinutes(1);
        await _service.RunOnceAsync(CancellationToken.None);

        _exports.Verify(e => e.DeleteExpiredAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }
}
