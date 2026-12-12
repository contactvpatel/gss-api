using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Interfaces.Services;
using GSS.Core.Models;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Public share links end to end on the real database, with the CAPTCHA provider faked: anyone holding the link opens
/// it after a CAPTCHA, each opening saves exactly one unnamed response marked with the link, a capped link never takes
/// more than its cap however many saves race, and a launch is served only by the routes of its own source.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class ShareLinkPublicFlowTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string UiBaseUrl = "https://gss.example.org";
    private const string GoodCaptcha = "captcha-ok";

    private readonly FakeCaptchaVerifier _captcha = new();

    private sealed record Seed(int SurveyId, int Name, int Choice, int Yes, int No);

    private sealed record Link(int ShareLinkId, string Token, Guid ApplicationId);

    [Fact]
    public async Task OpenAfterCaptcha_SavesOneUnnamedResponse_AndASecondSaveIsRefused()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreatePublicHost();
        using var manager = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var link = await CreateLinkAsync(manager, seed.SurveyId, "Public", "poster");

        var info = await GetAsync<ShareLinkInfoDto>(anonymous, $"/api/v1/share-links/{link.Token}");
        info.Should().Be(new ShareLinkInfoDto
        {
            SurveyName = "Hall feedback",
            AccessMode = "Public",
            State = ShareLinkStates.Open,
            CaptchaSiteKey = WebAppFactory.CaptchaSiteKey
        });

        DateTime before = DateTime.UtcNow;
        var opened = await OpenAsync(anonymous, link.Token);
        _captcha.Tokens.Should().Equal(GoodCaptcha);
        opened.HasResponse.Should().BeFalse();
        opened.ExpiresAt.Should().BeCloseTo(before.AddHours(2), TimeSpan.FromMinutes(1));

        var form = await GetAsync<SurveyLaunchFormDto>(anonymous, $"/api/v1/share-links/public-launches/{opened.LaunchKey}/form");
        (form.LaunchId, form.SurveyResponseId, form.Mode).Should().Be((opened.LaunchKey, (int?)null, "Respond"));

        var saved = await SaveAsync(anonymous, opened.LaunchKey, Answers(seed, "Visitor", seed.Yes));
        (saved.Created, saved.Completion).Should().Be((true, SurveyCompletionStates.None));
        (await ScalarAsync<string>($"""
            SELECT CONCAT([ApplicationId], '|', [CreatedBy], '|', [LastUpdatedBy], '|', ISNULL(CAST([PersonId] AS varchar(10)), 'null'), '|',
                          ISNULL(CAST([EventId] AS varchar(10)), 'null'), '|', ISNULL(CAST([SurveyOccurrenceId] AS varchar(10)), 'null'), '|',
                          ISNULL(CAST([DepartmentId] AS varchar(10)), 'null'), '|', ISNULL(CAST([PositionId] AS varchar(10)), 'null'))
            FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}
            """)).Should().Be($"{Upper(link.ApplicationId)}|0|0|null|null|null|null|null");

        // One response per opening: the second save on the same launch is refused and writes nothing.
        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/share-links/public-launches/{opened.LaunchKey}/response",
            Answers(seed, "Again", seed.No), HttpStatusCode.Conflict);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(1);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponseAnswer] WHERE [SurveyResponseId] = {saved.SurveyResponseId}")).Should().Be(2);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyLaunch] WHERE [LaunchKey] = '{opened.LaunchKey}' AND [ConsumedAt] IS NOT NULL"))
            .Should().Be(1);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyCompletionOutbox]")).Should().Be(0, "a link has no host to tell");

        // Opening again is a new, unnamed response.
        var second = await OpenAsync(anonymous, link.Token);
        (await SaveAsync(anonymous, second.LaunchKey, Answers(seed, "Another", seed.No))).SurveyResponseId.Should().NotBe(saved.SurveyResponseId);

        var links = await GetAsync<IReadOnlyList<SurveyShareLinkDto>>(manager, $"/api/v1/surveys/{seed.SurveyId}/share-links");
        links.Should().ContainSingle().Which.ResponseCount.Should().Be(2);
    }

    [Fact]
    public async Task LaunchesAndLinks_AreServedOnlyByTheRoutesOfTheirOwnMode()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreatePublicHost();
        using var signedIn = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var publicLink = await CreateLinkAsync(signedIn, seed.SurveyId, "Public", "public");
        var ssoLink = await CreateLinkAsync(signedIn, seed.SurveyId, "Sso", "signed-in");

        // A signed-in link never opens through the public route, and a public link never through the signed-in one.
        await ExpectAsync(anonymous, HttpMethod.Post, $"/api/v1/share-links/{ssoLink.Token}/public-launches",
            new OpenPublicShareLinkDto { CaptchaToken = GoodCaptcha }, HttpStatusCode.NotFound);
        await ExpectAsync(signedIn, HttpMethod.Post, $"/api/v1/share-links/{publicLink.Token}/launches", null, HttpStatusCode.NotFound);
        _captcha.Tokens.Should().BeEmpty("the CAPTCHA is asked only once the link is known to be a public, open one");

        var publicLaunch = await OpenAsync(anonymous, publicLink.Token);
        Guid signedInLaunch;
        using (var response = await signedIn.PostAsync($"/api/v1/share-links/{ssoLink.Token}/launches", null))
        {
            response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
            signedInLaunch = (await response.Content.ReadFromJsonAsync<Response<ShareLinkLaunchDto>>())!.Data!.LaunchKey;
        }

        // A public launch key on the signed-in routes is 404, even for a signed-in caller.
        await ExpectAsync(signedIn, HttpMethod.Get, $"/api/v1/share-links/launches/{publicLaunch.LaunchKey}/form", null, HttpStatusCode.NotFound);
        await ExpectAsync(signedIn, HttpMethod.Put, $"/api/v1/share-links/launches/{publicLaunch.LaunchKey}/response",
            Answers(seed, "x", seed.Yes), HttpStatusCode.NotFound);
        await ExpectAsync(signedIn, HttpMethod.Get, $"/api/v1/share-links/launches/{publicLaunch.LaunchKey}/assets/1", null, HttpStatusCode.NotFound);

        // A signed-in launch key on the public routes is 404 too.
        await ExpectAsync(anonymous, HttpMethod.Get, $"/api/v1/share-links/public-launches/{signedInLaunch}/form", null, HttpStatusCode.NotFound);
        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/share-links/public-launches/{signedInLaunch}/response",
            Answers(seed, "x", seed.Yes), HttpStatusCode.NotFound);
        await ExpectAsync(anonymous, HttpMethod.Get, $"/api/v1/share-links/public-launches/{signedInLaunch}/assets/1", null, HttpStatusCode.NotFound);

        // ... and the legacy entry serves neither.
        await ExpectAsync(anonymous, HttpMethod.Get, $"/api/v1/survey-launches/legacy/{publicLaunch.LaunchKey}/form", null, HttpStatusCode.NotFound);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(0);
    }

    [Fact]
    public async Task Captcha_Refused_Is400_Outage_Is503_AndNeitherOpensALaunch()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreatePublicHost();
        using var manager = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var link = await CreateLinkAsync(manager, seed.SurveyId, "Public", "captcha");

        _captcha.Result = CaptchaResult.Failed;
        await ExpectAsync(anonymous, HttpMethod.Post, $"/api/v1/share-links/{link.Token}/public-launches",
            new OpenPublicShareLinkDto { CaptchaToken = "bad" }, HttpStatusCode.BadRequest);

        _captcha.Result = CaptchaResult.Unavailable;
        using (var down = await anonymous.PostAsJsonAsync($"/api/v1/share-links/{link.Token}/public-launches",
                   new OpenPublicShareLinkDto { CaptchaToken = "any" }))
        {
            down.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable, await down.Content.ReadAsStringAsync());
            var body = (await down.Content.ReadFromJsonAsync<Response<object>>())!;
            body.Succeeded.Should().BeFalse();
            body.Errors.Should().ContainSingle().Which.StatusCode.Should().Be(503);
        }

        // A missing token never reaches the provider.
        await ExpectAsync(anonymous, HttpMethod.Post, $"/api/v1/share-links/{link.Token}/public-launches",
            new OpenPublicShareLinkDto { CaptchaToken = "  " }, HttpStatusCode.BadRequest);

        _captcha.Tokens.Should().Equal("bad", "any");
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyLaunch]")).Should().Be(0);
    }

    [Fact]
    public async Task ClosedLink_RefusesToOpen_WithoutAskingTheCaptcha()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreatePublicHost();
        using var manager = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var link = await CreateLinkAsync(manager, seed.SurveyId, "Public", "closed");
        await ScalarAsync<int>($"UPDATE [dbo].[SurveyShareLink] SET [ClosesAt] = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [SurveyShareLinkId] = {link.ShareLinkId}; SELECT 1");

        await ExpectAsync(anonymous, HttpMethod.Post, $"/api/v1/share-links/{link.Token}/public-launches",
            new OpenPublicShareLinkDto { CaptchaToken = GoodCaptcha }, HttpStatusCode.Conflict);

        _captcha.Tokens.Should().BeEmpty();
    }

    [Fact]
    public async Task AfterOpening_ClosingRevokingOrUnpublishing_StopsTheSave()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreatePublicHost();
        using var manager = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var link = await CreateLinkAsync(manager, seed.SurveyId, "Public", "changing");
        var closed = await OpenAsync(anonymous, link.Token);
        var revoked = await OpenAsync(anonymous, link.Token);
        var unpublished = await OpenAsync(anonymous, link.Token);
        string Save(Guid launchKey) => $"/api/v1/share-links/public-launches/{launchKey}/response";

        await ScalarAsync<int>($"UPDATE [dbo].[SurveyShareLink] SET [ClosesAt] = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [SurveyShareLinkId] = {link.ShareLinkId}; SELECT 1");
        await ExpectAsync(anonymous, HttpMethod.Put, Save(closed.LaunchKey), Answers(seed, "Late", seed.Yes), HttpStatusCode.Conflict);

        await ScalarAsync<int>($"UPDATE [dbo].[SurveyShareLink] SET [ClosesAt] = NULL, [IsActive] = 0 WHERE [SurveyShareLinkId] = {link.ShareLinkId}; SELECT 1");
        await ExpectAsync(anonymous, HttpMethod.Put, Save(revoked.LaunchKey), Answers(seed, "Late", seed.Yes), HttpStatusCode.NotFound);
        await ExpectAsync(anonymous, HttpMethod.Get, $"/api/v1/share-links/public-launches/{revoked.LaunchKey}/form", null, HttpStatusCode.NotFound);

        await ScalarAsync<int>($"UPDATE [dbo].[SurveyShareLink] SET [IsActive] = 1 WHERE [SurveyShareLinkId] = {link.ShareLinkId}; SELECT 1");
        await ScalarAsync<int>($"UPDATE [dbo].[Survey] SET [IsActive] = 0 WHERE [SurveyId] = {seed.SurveyId}; SELECT 1");
        await ExpectAsync(anonymous, HttpMethod.Put, Save(unpublished.LaunchKey), Answers(seed, "Late", seed.Yes), HttpStatusCode.Conflict);
        await ExpectAsync(anonymous, HttpMethod.Get, $"/api/v1/share-links/public-launches/{unpublished.LaunchKey}/form", null, HttpStatusCode.NotFound);

        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(0);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyLaunch] WHERE [ConsumedAt] IS NOT NULL")).Should().Be(0, "a refused save leaves its launch unused");
    }

    /// <summary>Twenty people answer a link capped at five at the same moment: exactly five responses, the rest refused.</summary>
    [Fact]
    public async Task CappedLink_UnderConcurrentSaves_TakesExactlyItsCap()
    {
        const int cap = 5;
        const int people = 20;
        var seed = await ArrangeAsync("No");
        // Room for every racing save's transaction plus the reads before it, so the pool never decides the outcome.
        using var host = CreatePublicHost(new Dictionary<string, string?>
        {
            ["DbConnectionSettings:Read:MaxPoolSize"] = "100",
            ["DbConnectionSettings:Write:MaxPoolSize"] = "100"
        });
        using var manager = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var link = await CreateLinkAsync(manager, seed.SurveyId, "Public", "capped", cap);
        var launches = new List<ShareLinkLaunchDto>();
        for (int i = 0; i < people; i++)
        {
            launches.Add(await OpenAsync(anonymous, link.Token));
        }

        var statuses = await Task.WhenAll(launches.Select(async l =>
        {
            using var response = await anonymous.PutAsJsonAsync($"/api/v1/share-links/public-launches/{l.LaunchKey}/response",
                Answers(seed, "Crowd", seed.Yes));
            return response.StatusCode;
        }));

        statuses.Count(s => s == HttpStatusCode.OK).Should().Be(cap);
        statuses.Count(s => s == HttpStatusCode.Conflict).Should().Be(people - cap);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId} AND [IsDeleted] = 0")).Should().Be(cap);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyLaunch] WHERE [ConsumedAt] IS NOT NULL")).Should().Be(cap);
        (await GetAsync<ShareLinkInfoDto>(anonymous, $"/api/v1/share-links/{link.Token}")).State.Should().Be(ShareLinkStates.Full);
        await ExpectAsync(anonymous, HttpMethod.Post, $"/api/v1/share-links/{link.Token}/public-launches",
            new OpenPublicShareLinkDto { CaptchaToken = GoodCaptcha }, HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("/api/v1/share-links/short/public-launches")]
    [InlineData("/api/v1/share-links/AAAAAAAAAAAAAAAAAAAAAAA/public-launches")]
    public async Task MalformedToken_Is404_WithoutAskingTheCaptcha(string url)
    {
        using var host = CreatePublicHost();
        // Signed in: an unmatched route falls to the authentication fallback, which answers 401 to an anonymous caller.
        using var client = SignedInClient(host);

        await ExpectAsync(client, HttpMethod.Post, url, new OpenPublicShareLinkDto { CaptchaToken = GoodCaptcha }, HttpStatusCode.NotFound);

        _captcha.Tokens.Should().BeEmpty();
    }

    [Theory]
    [InlineData("GET", "/api/v1/share-links/short")]
    [InlineData("GET", "/api/v1/share-links/AAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("POST", "/api/v1/share-links/short/public-launches")]
    [InlineData("POST", "/api/v1/share-links/short/launches")]
    [InlineData("GET", "/api/v1/share-links/short/anything/else")]
    public async Task MalformedToken_FromAnAnonymousCaller_Is404_NotA401(string method, string url)
    {
        using var host = CreatePublicHost();
        using var client = AnonymousClient(host);

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = method == "POST" ? JsonContent.Create(new OpenPublicShareLinkDto { CaptchaToken = GoodCaptcha }) : null
        });

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        string body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("\"succeeded\":false").And.Contain("Share link not found").And.NotContain("short");
        _captcha.Tokens.Should().BeEmpty();
    }

    [Fact]
    public async Task BlankSubmission_IsRefused_TakesNoCapSlot_AndTheLaunchStaysUsable()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreatePublicHost();
        using var manager = SignedInClient(host);
        using var anonymous = AnonymousClient(host);
        var link = await CreateLinkAsync(manager, seed.SurveyId, "Public", "poster", cap: 1);
        var opened = await OpenAsync(anonymous, link.Token);

        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/share-links/public-launches/{opened.LaunchKey}/response",
            new SaveSurveyLaunchResponseDto { Answers = [] }, HttpStatusCode.BadRequest);

        // Nothing was consumed: the same launch still saves a real answer into the link's only slot.
        var saved = await SaveAsync(anonymous, opened.LaunchKey, Answers(seed, "Asha", seed.Yes));
        saved.Created.Should().BeTrue();
    }

    [Fact]
    public async Task CatchAll_DoesNotShadowTheRealRoutes()
    {
        using var host = CreatePublicHost();
        using var client = AnonymousClient(host);

        // A well-formed but unknown token reaches the real action (its own 404), and a PUT to a launch key is not the catch-all's.
        using var info = await client.GetAsync("/api/v1/share-links/AAAAAAAAAAAAAAAAAAAAAA");
        info.StatusCode.Should().Be(HttpStatusCode.NotFound);
        using var save = await client.PutAsJsonAsync("/api/v1/share-links/public-launches/not-a-launch/response", new { });
        save.StatusCode.Should().NotBe(HttpStatusCode.MethodNotAllowed);
    }

    private WebApplicationFactory<GSS.Api.Program> CreatePublicHost(Dictionary<string, string?>? settings = null)
    {
        Dictionary<string, string?> overrides = new(settings ?? []) { ["ShareLinks:UiBaseUrl"] = UiBaseUrl };
        return CreateHost(Factory).WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(overrides));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ICaptchaVerifier>();
                services.AddSingleton<ICaptchaVerifier>(_captcha);
            });
        });
    }

    private static HttpClient SignedInClient(WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FakeSsoV2Service.ValidToken);
        return client;
    }

    /// <summary>No bearer: the derived host's clients would otherwise inherit the factory's.</summary>
    private static HttpClient AnonymousClient(WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = null;
        return client;
    }

    private async Task<Seed> ArrangeAsync(string anonymityName)
    {
        await ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Others");
        int anonymity = await InsertCodeAsync("SurveyAnonymousTypeId", anonymityName);
        int textBox = await InsertCodeAsync("QuestionTypeId", "Text Box");
        int dropDown = await InsertCodeAsync("QuestionTypeId", "Drop Down");
        int name = await InsertQuestionAsync("First Name", textBox);
        int choice = await InsertQuestionAsync("Attending", dropDown);
        int yes = await InsertChoiceAsync(choice, "Yes", 1);
        int no = await InsertChoiceAsync(choice, "No", 2);

        using var host = CreateHost(Factory);
        using var client = SignedInClient(host);
        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", "public-survey", new CreateSurveyDto
        {
            Name = "Hall feedback",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = subType,
            SurveyAssignmentTypeId = assignment,
            SurveyAnonymousTypeId = anonymity
        });
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"/api/v1/surveys/{survey.SurveyId}/questions", "public-questions",
            new AddSurveyQuestionsDto { QuestionIds = [name, choice] });
        await ScalarAsync<int>($"UPDATE [dbo].[Survey] SET [IsActive] = 1 WHERE [SurveyId] = {survey.SurveyId}; SELECT 1");
        return new Seed(survey.SurveyId, name, choice, yes, no);
    }

    private static async Task<Link> CreateLinkAsync(HttpClient client, int surveyId, string mode, string label, int? cap = null)
    {
        var link = await PostAsync<SurveyShareLinkDto>(client, $"/api/v1/surveys/{surveyId}/share-links", $"public-link-{label}",
            new CreateSurveyShareLinkDto { AccessMode = mode, Label = label, MaxResponses = cap });
        // The create response carries no address (the idempotency store keeps it); the list shows it.
        link.Url.Should().BeNull();
        var listed = (await GetAsync<IReadOnlyList<SurveyShareLinkDto>>(client, $"/api/v1/surveys/{surveyId}/share-links"))
            .Single(l => l.ShareLinkId == link.ShareLinkId);
        listed.Url.Should().StartWith($"{UiBaseUrl}/f/");
        string token = listed.Url![(UiBaseUrl.Length + 3)..];
        Guid application = await ScalarAsync<Guid>($"SELECT [ApplicationId] FROM [dbo].[SurveyShareLink] WHERE [SurveyShareLinkId] = {link.ShareLinkId}");
        return new Link(link.ShareLinkId, token, application);
    }

    private static async Task<int> InsertChoiceAsync(int questionId, string text, int order)
    {
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'{text}', {Department}, 0, 1, 1)");
        await InsertAsync(
            $"INSERT INTO [dbo].[QuestionResponse] ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({questionId}, {response}, {order}, 0, 1, 1)");
        return response;
    }

    private static SaveSurveyLaunchResponseDto Answers(Seed seed, string name, int choice) => new()
    {
        Answers = [new() { QuestionId = seed.Name, Value = name }, new() { QuestionId = seed.Choice, ResponseId = choice }]
    };

    private static async Task<ShareLinkLaunchDto> OpenAsync(HttpClient client, string token)
    {
        using var response = await client.PostAsJsonAsync($"/api/v1/share-links/{token}/public-launches",
            new OpenPublicShareLinkDto { CaptchaToken = GoodCaptcha });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<ShareLinkLaunchDto>>())!.Data!;
    }

    private static async Task<SurveyLaunchSavedDto> SaveAsync(HttpClient client, Guid launchKey, SaveSurveyLaunchResponseDto body)
    {
        using var response = await client.PutAsJsonAsync($"/api/v1/share-links/public-launches/{launchKey}/response", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<SurveyLaunchSavedDto>>())!.Data!;
    }

    private static async Task ExpectAsync(HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode status)
    {
        using HttpRequestMessage request = new(method, url) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        using var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync());
    }

    private static string Upper(Guid id) => id.ToString().ToUpperInvariant();

    /// <summary>The CAPTCHA provider: answers <see cref="Result"/> and records each token it was asked about.</summary>
    private sealed class FakeCaptchaVerifier : ICaptchaVerifier
    {
        private readonly List<string> _tokens = [];

        public CaptchaResult Result { get; set; } = CaptchaResult.Passed;

        public IReadOnlyList<string> Tokens
        {
            get
            {
                lock (_tokens)
                {
                    return [.. _tokens];
                }
            }
        }

        public Task<CaptchaResult> VerifyAsync(string captchaToken, string? clientIp, CancellationToken cancellationToken)
        {
            lock (_tokens)
            {
                _tokens.Add(captchaToken);
            }

            return Task.FromResult(Result);
        }
    }
}
