using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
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
/// Signed-in share links end to end on the real database: a manager's links open for the signed-in person, answers
/// land in the legacy response tables marked with the link that first collected them, one response per person across
/// all the survey's signed-in links (also when two first saves race), and unpublishing stops opening and saving.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class ShareLinkSignedInFlowTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string UiBaseUrl = "https://gss.example.org";
    private static readonly int Person = int.Parse(FakeSsoV2Service.TestUserId, System.Globalization.CultureInfo.InvariantCulture);

    private sealed record Seed(int SurveyId, int Name, int Choice, int Yes, int No);

    private sealed record Link(int ShareLinkId, string Token, Guid ApplicationId);

    [Fact]
    public async Task CreateWithAnIdempotencyKey_NeverStoresTheTokenInThePlainIdempotencyRow_ButTheListShowsTheUrl()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreateShareLinkHost();
        using var manager = SignedInClient(host);

        var link = await CreateLinkAsync(manager, seed.SurveyId, "idem");

        string stored = await ScalarAsync<string>("SELECT CAST([responsebody] AS nvarchar(max)) FROM [dbo].[IdempotencyKey] WHERE [idempotencykey] = 'share-link-idem'");
        stored.Should().Contain("shareLinkId").And.NotContain(link.Token).And.NotContain("/f/");
    }

    [Fact]
    public async Task FirstSaveInserts_EditThroughAnotherLinkUpdatesIt_KeepsItsLink_AndCountsOnce()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreateShareLinkHost();
        using var manager = SignedInClient(host);
        using var anonymous = host.CreateClient();
        anonymous.DefaultRequestHeaders.Authorization = null;
        var first = await CreateLinkAsync(manager, seed.SurveyId, "first");
        var second = await CreateLinkAsync(manager, seed.SurveyId, "second");

        // Anyone may look at a link before signing in.
        var info = await GetAsync<ShareLinkInfoDto>(anonymous, $"/api/v1/share-links/{first.Token}");
        info.Should().Be(new ShareLinkInfoDto { SurveyName = "Hall feedback", AccessMode = "Sso", State = ShareLinkStates.Open });

        // Opening needs sign-in.
        using (var unauthorized = await anonymous.PostAsync($"/api/v1/share-links/{first.Token}/launches", null))
        {
            unauthorized.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        var opened = await OpenAsync(manager, first.Token);
        opened.HasResponse.Should().BeFalse();
        var form = await GetAsync<SurveyLaunchFormDto>(manager, $"/api/v1/share-links/launches/{opened.LaunchKey}/form");
        (form.LaunchId, form.SurveyResponseId, form.Mode).Should().Be((opened.LaunchKey, (int?)null, "Respond"));
        form.Answers.Should().BeEmpty();

        var saved = await SaveAsync(manager, opened.LaunchKey, Answers(seed, "Asha", seed.Yes));
        (saved.Created, saved.Completion).Should().Be((true, SurveyCompletionStates.None));
        (await ScalarAsync<string>($"""
            SELECT CONCAT([ApplicationId], '|', [CreatedBy], '|', [LastUpdatedBy], '|', ISNULL(CAST([PersonId] AS varchar(10)), 'null'), '|',
                          ISNULL(CAST([EventId] AS varchar(10)), 'null'), '|', ISNULL(CAST([SurveyOccurrenceId] AS varchar(10)), 'null'))
            FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}
            """)).Should().Be($"{Upper(first.ApplicationId)}|{Person}|{Person}|{Person}|null|null");

        // Through the second link: the same response, shown and then updated in place.
        var reopened = await OpenAsync(manager, second.Token);
        reopened.HasResponse.Should().BeTrue();
        var again = await GetAsync<SurveyLaunchFormDto>(manager, $"/api/v1/share-links/launches/{reopened.LaunchKey}/form");
        again.SurveyResponseId.Should().Be(saved.SurveyResponseId);
        again.Answers.Select(a => (a.QuestionId, a.ResponseId, a.Value)).Should().Equal((seed.Name, null, "Asha"), (seed.Choice, seed.Yes, null));

        var updated = await SaveAsync(manager, reopened.LaunchKey, Answers(seed, "Asha", seed.No));
        (updated.SurveyResponseId, updated.Created).Should().Be((saved.SurveyResponseId, false));
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(1);
        (await ScalarAsync<string>($"SELECT CAST([ApplicationId] AS varchar(36)) FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}"))
            .Should().Be(Upper(first.ApplicationId));
        (await ScalarAsync<int>($"SELECT [ResponseId] FROM [dbo].[SurveyResponseAnswer] WHERE [SurveyResponseId] = {saved.SurveyResponseId} AND [QuestionId] = {seed.Choice}"))
            .Should().Be(seed.No);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyCompletionOutbox]")).Should().Be(0, "a link has no host to tell");

        // Counted once, under the link that first collected it.
        var links = await GetAsync<IReadOnlyList<SurveyShareLinkDto>>(manager, $"/api/v1/surveys/{seed.SurveyId}/share-links");
        links.Select(l => (l.ShareLinkId, l.ResponseCount)).Should().Equal((first.ShareLinkId, 1), (second.ShareLinkId, 0));

        // A launch belongs to its own routes: the legacy entry never serves it.
        using var legacy = await anonymous.GetAsync($"/api/v1/survey-launches/legacy/{opened.LaunchKey}/form");
        legacy.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeletingTheLinkThatCollectedMyResponse_StillFindsIt_ThroughAnotherLink()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreateShareLinkHost();
        using var client = SignedInClient(host);
        var first = await CreateLinkAsync(client, seed.SurveyId, "deleted-later");
        var second = await CreateLinkAsync(client, seed.SurveyId, "still-active");
        var saved = await SaveAsync(client, (await OpenAsync(client, first.Token)).LaunchKey, Answers(seed, "Asha", seed.Yes));

        using (var deleted = await client.DeleteAsync($"/api/v1/surveys/{seed.SurveyId}/share-links/{first.ShareLinkId}"))
        {
            deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        }

        // The deleted link opens nothing, but the person's response it collected is still theirs.
        await ExpectAsync(client, HttpMethod.Post, $"/api/v1/share-links/{first.Token}/launches", null, HttpStatusCode.NotFound);
        var opened = await OpenAsync(client, second.Token);
        opened.HasResponse.Should().BeTrue();
        (await GetAsync<SurveyLaunchFormDto>(client, $"/api/v1/share-links/launches/{opened.LaunchKey}/form"))
            .SurveyResponseId.Should().Be(saved.SurveyResponseId);

        var updated = await SaveAsync(client, opened.LaunchKey, Answers(seed, "Asha", seed.No));
        (updated.SurveyResponseId, updated.Created).Should().Be((saved.SurveyResponseId, false));
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId} AND [IsDeleted] = 0")).Should().Be(1);
        (await ScalarAsync<string>($"SELECT CAST([ApplicationId] AS varchar(36)) FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}"))
            .Should().Be(Upper(first.ApplicationId));

        // The active link's own count and state are its own: the deleted link's response is not counted under it.
        var links = await GetAsync<IReadOnlyList<SurveyShareLinkDto>>(client, $"/api/v1/surveys/{seed.SurveyId}/share-links");
        links.Select(l => (l.ShareLinkId, l.ResponseCount)).Should().Equal((second.ShareLinkId, 0));
        (await GetAsync<ShareLinkInfoDto>(client, $"/api/v1/share-links/{second.Token}")).State.Should().Be(ShareLinkStates.Open);
    }

    [Fact]
    public async Task AnonymousSurvey_StoresNoPerson_ButStillFindsMyResponse()
    {
        var seed = await ArrangeAsync("Yes");
        using var host = CreateShareLinkHost();
        using var client = SignedInClient(host);
        var link = await CreateLinkAsync(client, seed.SurveyId, "anonymous");

        var opened = await OpenAsync(client, link.Token);
        var saved = await SaveAsync(client, opened.LaunchKey, Answers(seed, "Hidden", seed.Yes));
        (await ScalarAsync<string>($"""
            SELECT CONCAT(ISNULL(CAST([PersonId] AS varchar(10)), 'null'), '|', [CreatedBy])
            FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}
            """)).Should().Be($"null|{Person}");

        var reopened = await OpenAsync(client, link.Token);
        reopened.HasResponse.Should().BeTrue();
        var form = await GetAsync<SurveyLaunchFormDto>(client, $"/api/v1/share-links/launches/{reopened.LaunchKey}/form");
        (form.SurveyResponseId, form.Anonymity).Should().Be(((int?)saved.SurveyResponseId, "Yes"));
        (await SaveAsync(client, reopened.LaunchKey, Answers(seed, "Hidden", seed.No))).SurveyResponseId.Should().Be(saved.SurveyResponseId);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(1);
    }

    [Fact]
    public async Task ConcurrentFirstSaves_ByOnePerson_MakeOneResponse()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreateShareLinkHost();
        using var client = SignedInClient(host);
        var first = await CreateLinkAsync(client, seed.SurveyId, "race-1");
        var second = await CreateLinkAsync(client, seed.SurveyId, "race-2");
        var launches = new[]
        {
            await OpenAsync(client, first.Token),
            await OpenAsync(client, second.Token),
            await OpenAsync(client, first.Token),
            await OpenAsync(client, second.Token)
        };

        var saves = await Task.WhenAll(launches.Select(l => SaveAsync(client, l.LaunchKey, Answers(seed, "Race", seed.Yes))));

        saves.Select(s => s.SurveyResponseId).Distinct().Should().ContainSingle();
        saves.Count(s => s.Created).Should().Be(1);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId} AND [IsDeleted] = 0")).Should().Be(1);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponseAnswer] WHERE [SurveyResponseId] = {saves[0].SurveyResponseId} AND [IsDeleted] = 0"))
            .Should().Be(2, "later saves update the first save's answers instead of adding more");
    }

    [Fact]
    public async Task Unpublishing_AfterOpening_StopsTheForm_TheSave_AndOpening()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreateShareLinkHost();
        using var client = SignedInClient(host);
        var link = await CreateLinkAsync(client, seed.SurveyId, "unpublish");
        var opened = await OpenAsync(client, link.Token);

        await ScalarAsync<int>($"UPDATE [dbo].[Survey] SET [IsActive] = 0 WHERE [SurveyId] = {seed.SurveyId}; SELECT 1");

        await ExpectAsync(client, HttpMethod.Get, $"/api/v1/share-links/launches/{opened.LaunchKey}/form", null, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Put, $"/api/v1/share-links/launches/{opened.LaunchKey}/response",
            Answers(seed, "Late", seed.Yes), HttpStatusCode.Conflict);
        await ExpectAsync(client, HttpMethod.Get, $"/api/v1/share-links/{link.Token}", null, HttpStatusCode.NotFound);
        await ExpectAsync(client, HttpMethod.Post, $"/api/v1/share-links/{link.Token}/launches", null, HttpStatusCode.NotFound);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(0);
    }

    [Fact]
    public async Task ClosedLink_RefusesANewResponse_ButLetsAnExistingOneBeChanged()
    {
        var seed = await ArrangeAsync("No");
        using var host = CreateShareLinkHost();
        using var client = SignedInClient(host);
        var link = await CreateLinkAsync(client, seed.SurveyId, "closing");
        var opened = await OpenAsync(client, link.Token);
        var saved = await SaveAsync(client, opened.LaunchKey, Answers(seed, "Early", seed.Yes));

        await ScalarAsync<int>($"UPDATE [dbo].[SurveyShareLink] SET [ClosesAt] = DATEADD(MINUTE, -1, SYSUTCDATETIME()) WHERE [SurveyShareLinkId] = {link.ShareLinkId}; SELECT 1");
        (await GetAsync<ShareLinkInfoDto>(client, $"/api/v1/share-links/{link.Token}")).State.Should().Be(ShareLinkStates.Closed);

        var reopened = await OpenAsync(client, link.Token);
        reopened.HasResponse.Should().BeTrue();
        (await SaveAsync(client, reopened.LaunchKey, Answers(seed, "Fixed", seed.No))).SurveyResponseId.Should().Be(saved.SurveyResponseId);

        // Without a response the closed link refuses the person.
        await ScalarAsync<int>($"UPDATE [dbo].[SurveyResponse] SET [IsDeleted] = 1 WHERE [SurveyResponseId] = {saved.SurveyResponseId}; SELECT 1");
        await ExpectAsync(client, HttpMethod.Post, $"/api/v1/share-links/{link.Token}/launches", null, HttpStatusCode.Conflict);
        await ExpectAsync(client, HttpMethod.Put, $"/api/v1/share-links/launches/{reopened.LaunchKey}/response",
            Answers(seed, "New", seed.Yes), HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("GET", "/api/v1/share-links/short")]
    [InlineData("GET", "/api/v1/share-links/AAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("GET", "/api/v1/share-links/AAAAAAAAAAAAAAAAAAAA%2B%2F")]
    [InlineData("POST", "/api/v1/share-links/short/launches")]
    [InlineData("POST", "/api/v1/share-links/AAAAAAAAAAAAAAAAAAAAAAA/launches")]
    [InlineData("POST", "/api/v1/share-links/AAAAAAAAAAAAAAAAAAAA.~/launches")]
    public async Task MalformedToken_Is404_WithoutReachingTheService(string method, string url)
    {
        var service = new CountingShareLinkLaunchService();
        using var host = CreateHost(Factory).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IShareLinkLaunchService>();
            services.AddSingleton<IShareLinkLaunchService>(service);
        }));
        using var client = SignedInClient(host);

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        service.Calls.Should().Be(0);

        // A well-formed token does reach it.
        using var wellFormed = await client.GetAsync($"/api/v1/share-links/{ShareLinkTokens.Generate()}");
        wellFormed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        service.Calls.Should().Be(1);
    }

    private WebApplicationFactory<GSS.Api.Program> CreateShareLinkHost()
    {
        return CreateHost(Factory).WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["ShareLinks:UiBaseUrl"] = UiBaseUrl })));
    }

    private HttpClient SignedInClient(WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", FakeSsoV2Service.ValidToken);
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
        int yes = await InsertResponseAsync(choice, "Yes", 1);
        int no = await InsertResponseAsync(choice, "No", 2);

        using var host = CreateHost(Factory);
        using var client = SignedInClient(host);
        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", "share-survey", new CreateSurveyDto
        {
            Name = "Hall feedback",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = subType,
            SurveyAssignmentTypeId = assignment,
            SurveyAnonymousTypeId = anonymity
        });
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"/api/v1/surveys/{survey.SurveyId}/questions", "share-questions",
            new AddSurveyQuestionsDto { QuestionIds = [name, choice] });
        await ScalarAsync<int>($"UPDATE [dbo].[Survey] SET [IsActive] = 1 WHERE [SurveyId] = {survey.SurveyId}; SELECT 1");
        return new Seed(survey.SurveyId, name, choice, yes, no);
    }

    private static async Task<Link> CreateLinkAsync(HttpClient client, int surveyId, string label)
    {
        var link = await PostAsync<SurveyShareLinkDto>(client, $"/api/v1/surveys/{surveyId}/share-links", $"share-link-{label}",
            new CreateSurveyShareLinkDto { AccessMode = "Sso", Label = label });
        // The create response carries no address (the idempotency store keeps it); the list shows it.
        link.Url.Should().BeNull();
        var listed = (await GetAsync<IReadOnlyList<SurveyShareLinkDto>>(client, $"/api/v1/surveys/{surveyId}/share-links"))
            .Single(l => l.ShareLinkId == link.ShareLinkId);
        listed.Url.Should().StartWith($"{UiBaseUrl}/f/");
        string token = listed.Url![(UiBaseUrl.Length + 3)..];
        Guid application = await ScalarAsync<Guid>($"SELECT [ApplicationId] FROM [dbo].[SurveyShareLink] WHERE [SurveyShareLinkId] = {link.ShareLinkId}");
        return new Link(link.ShareLinkId, token, application);
    }

    private static async Task<int> InsertResponseAsync(int questionId, string text, int order)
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
        using var response = await client.PostAsync($"/api/v1/share-links/{token}/launches", null);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<ShareLinkLaunchDto>>())!.Data!;
    }

    private static async Task<SurveyLaunchSavedDto> SaveAsync(HttpClient client, Guid launchKey, SaveSurveyLaunchResponseDto body)
    {
        using var response = await client.PutAsJsonAsync($"/api/v1/share-links/launches/{launchKey}/response", body);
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

    /// <summary>Counts every call and finds nothing, to prove routing stops a malformed token first.</summary>
    private sealed class CountingShareLinkLaunchService : IShareLinkLaunchService
    {
        private int _calls;

        public int Calls => _calls;

        public Task<Result<ShareLinkInfoDto>> GetInfoAsync(string token, CancellationToken cancellationToken = default) =>
            Count<ShareLinkInfoDto>();

        public Task<Result<ShareLinkLaunchDto>> OpenSignedInAsync(string token, int personId, CancellationToken cancellationToken = default) =>
            Count<ShareLinkLaunchDto>();

        public Task<Result<SurveyLaunchFormDto>> GetSignedInFormAsync(Guid launchKey, int personId, CancellationToken cancellationToken = default) =>
            Count<SurveyLaunchFormDto>();

        public Task<Result<SurveyLaunchSavedDto>> SaveSignedInResponseAsync(
            Guid launchKey, int personId, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default) =>
            Count<SurveyLaunchSavedDto>();

        public Task<Result<DesignAssetFileDto>> GetSignedInAssetAsync(
            Guid launchKey, int personId, int designAssetId, CancellationToken cancellationToken = default) =>
            Count<DesignAssetFileDto>();

        public Task<Result<ShareLinkLaunchDto>> OpenPublicAsync(
            string token, string captchaToken, string? clientIp, CancellationToken cancellationToken = default) =>
            Count<ShareLinkLaunchDto>();

        public Task<Result<SurveyLaunchFormDto>> GetPublicFormAsync(Guid launchKey, CancellationToken cancellationToken = default) =>
            Count<SurveyLaunchFormDto>();

        public Task<Result<SurveyLaunchSavedDto>> SavePublicResponseAsync(
            Guid launchKey, SaveSurveyLaunchResponseDto dto, CancellationToken cancellationToken = default) =>
            Count<SurveyLaunchSavedDto>();

        public Task<Result<DesignAssetFileDto>> GetPublicAssetAsync(
            Guid launchKey, int designAssetId, CancellationToken cancellationToken = default) =>
            Count<DesignAssetFileDto>();

        private Task<Result<T>> Count<T>()
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(Result<T>.NotFound());
        }
    }
}
