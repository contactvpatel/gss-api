using System.Net;
using System.Text;
using FluentAssertions;
using GSS.Core.Exceptions;
using GSS.Core.Models;
using GSS.Infrastructure.Interfaces;
using GSS.Infrastructure.Services.External;
using GSS.UnitTests.Common;
using GSS.Util.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace GSS.UnitTests.Infrastructure.Services.External;

/// <summary>
/// The CAPTCHA verdict: only the provider's <c>success: true</c> passes, a refused token fails, and anything that is
/// not a verdict on the token (an outage, a timeout, an unreadable answer, our own bad secret) is Unavailable, so the
/// public open fails closed. Neither the secret nor the token ever reaches a log.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class TurnstileCaptchaServiceTests
{
    private const string VerifyUrl = "https://challenges.cloudflare.com/turnstile/v0/siteverify";
    private const string Secret = "sentinel-captcha-secret";
    private const string CaptchaToken = "sentinel-captcha-token";

    private readonly RecordingLogger _logger = new();
    private readonly Mock<IDapperTransactionManager> _transactions = new();

    private TurnstileCaptchaService Service(HttpMessageHandler handler) => new(
        new HttpClient(handler),
        _transactions.Object,
        Options.Create(new CaptchaOptions { VerifyUrl = VerifyUrl, SiteKey = "site", SecretKey = Secret }),
        _logger);

    [Fact]
    public async Task Success_Passes_AndPostsTheSecretTokenAndClientIpAsAForm()
    {
        Handler handler = new(HttpStatusCode.OK, """{"success":true,"error-codes":[],"hostname":"gss.example.org"}""");

        var result = await Service(handler).VerifyAsync(CaptchaToken, "203.0.113.7", CancellationToken.None);

        result.Should().Be(CaptchaResult.Passed);
        handler.Method.Should().Be(HttpMethod.Post);
        handler.Uri.Should().Be(new Uri(VerifyUrl));
        handler.MediaType.Should().Be("application/x-www-form-urlencoded");
        handler.Form.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["secret"] = Secret,
            ["response"] = CaptchaToken,
            ["remoteip"] = "203.0.113.7"
        });
    }

    [Fact]
    public async Task NoClientIp_LeavesRemoteIpOut()
    {
        Handler handler = new(HttpStatusCode.OK, """{"success":true}""");

        (await Service(handler).VerifyAsync(CaptchaToken, null, CancellationToken.None)).Should().Be(CaptchaResult.Passed);

        handler.Form!.Keys.Should().BeEquivalentTo("secret", "response");
    }

    [Theory]
    [InlineData("""{"success":false,"error-codes":["invalid-input-response"]}""")]
    [InlineData("""{"success":false,"error-codes":["timeout-or-duplicate"]}""")]
    [InlineData("""{"success":false,"error-codes":["missing-input-response"]}""")]
    [InlineData("""{"success":false,"error-codes":[]}""")]
    [InlineData("""{"success":false}""")]
    public async Task RefusedToken_Fails(string body)
    {
        (await Service(new Handler(HttpStatusCode.OK, body)).VerifyAsync(CaptchaToken, "203.0.113.7", CancellationToken.None))
            .Should().Be(CaptchaResult.Failed);
    }

    /// <summary>Our own secret refused, or the provider's internal error: not the respondent's fault, so not a 400.</summary>
    [Theory]
    [InlineData("""{"success":false,"error-codes":["invalid-input-secret"]}""")]
    [InlineData("""{"success":false,"error-codes":["missing-input-secret"]}""")]
    [InlineData("""{"success":false,"error-codes":["internal-error"]}""")]
    [InlineData("""{"success":false,"error-codes":["invalid-input-response","internal-error"]}""")]
    public async Task ProviderOrSecretError_IsUnavailable(string body)
    {
        (await Service(new Handler(HttpStatusCode.OK, body)).VerifyAsync(CaptchaToken, null, CancellationToken.None))
            .Should().Be(CaptchaResult.Unavailable);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.BadGateway, "oops")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.BadRequest, """{"success":false}""")]
    public async Task HttpFailure_IsUnavailable(HttpStatusCode status, string body)
    {
        (await Service(new Handler(status, body)).VerifyAsync(CaptchaToken, null, CancellationToken.None))
            .Should().Be(CaptchaResult.Unavailable);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"success":"true"}""")]
    [InlineData("""{"success":1}""")]
    public async Task MalformedAnswer_IsUnavailable(string body)
    {
        (await Service(new Handler(HttpStatusCode.OK, body)).VerifyAsync(CaptchaToken, null, CancellationToken.None))
            .Should().Be(CaptchaResult.Unavailable);
    }

    [Fact]
    public async Task ConnectionFailure_IsUnavailable()
    {
        var handler = new ThrowingHandler(new HttpRequestException("Connection refused"));

        (await Service(handler).VerifyAsync(CaptchaToken, null, CancellationToken.None)).Should().Be(CaptchaResult.Unavailable);
    }

    /// <summary>The client's own timeout surfaces as a TaskCanceledException the caller did not ask for.</summary>
    [Fact]
    public async Task Timeout_IsUnavailable()
    {
        var handler = new ThrowingHandler(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout",
            new TimeoutException()));

        (await Service(handler).VerifyAsync(CaptchaToken, null, CancellationToken.None)).Should().Be(CaptchaResult.Unavailable);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        var handler = new ThrowingHandler(new TaskCanceledException("canceled", null, cancelled.Token));

        Func<Task> act = () => Service(handler).VerifyAsync(CaptchaToken, null, cancelled.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>The existing guard: an external call inside a Unit of Work is a bug, never a verdict.</summary>
    [Fact]
    public async Task InsideAnOpenTransaction_Throws_AndSendsNothing()
    {
        _transactions.Setup(t => t.GetCurrentTransaction()).Returns(Mock.Of<System.Data.IDbTransaction>());
        Handler handler = new(HttpStatusCode.OK, """{"success":true}""");

        Func<Task> act = () => Service(handler).VerifyAsync(CaptchaToken, null, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*transaction*");
        handler.Method.Should().BeNull();
    }

    [Fact]
    public async Task BlankToken_IsABug()
    {
        Func<Task> act = () => Service(new Handler(HttpStatusCode.OK, "{}")).VerifyAsync(" ", null, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task AnUnavailableOutcome_IsNotLoggedHere_BecauseTheHandlerLogsTheResultingExceptionOnce()
    {
        await Service(new Handler(HttpStatusCode.OK, """{"success":false,"error-codes":["invalid-input-secret"]}""")).VerifyAsync(CaptchaToken, null, CancellationToken.None);
        await Service(new Handler(HttpStatusCode.ServiceUnavailable, "")).VerifyAsync(CaptchaToken, null, CancellationToken.None);
        await Service(new Handler(HttpStatusCode.OK, "not json")).VerifyAsync(CaptchaToken, null, CancellationToken.None);

        _logger.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task NeitherTheSecretNorTheToken_IsLogged()
    {
        await Service(new Handler(HttpStatusCode.OK, """{"success":false,"error-codes":["invalid-input-secret"]}""")).VerifyAsync(CaptchaToken, "203.0.113.7", CancellationToken.None);
        await Service(new Handler(HttpStatusCode.OK, """{"success":false,"error-codes":["invalid-input-response"]}""")).VerifyAsync(CaptchaToken, "203.0.113.7", CancellationToken.None);
        await Service(new Handler(HttpStatusCode.BadRequest, $"echo {Secret} {CaptchaToken}")).VerifyAsync(CaptchaToken, null, CancellationToken.None);
        await Service(new Handler(HttpStatusCode.OK, "not json")).VerifyAsync(CaptchaToken, null, CancellationToken.None);

        _logger.Entries.Should().NotBeEmpty();
        _logger.Entries.Should().AllSatisfy(entry =>
        {
            entry.Should().NotContain(Secret);
            entry.Should().NotContain(CaptchaToken);
        });
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? Uri { get; private set; }
        public string? MediaType { get; private set; }
        public Dictionary<string, string>? Form { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Uri = request.RequestUri;
            MediaType = request.Content?.Headers.ContentType?.MediaType;
            string content = await request.Content!.ReadAsStringAsync(cancellationToken);
            Form = content.Split('&').Select(pair => pair.Split('=', 2)).ToDictionary(pair => pair[0], pair => WebUtility.UrlDecode(pair[1]));
            return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }

    /// <summary>Every rendered message, with its exception, as one string.</summary>
    private sealed class RecordingLogger : ILogger<TurnstileCaptchaService>
    {
        public List<string> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            Entries.Add(formatter(state, exception) + " " + exception);
        }
    }
}
