using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Interfaces.Services;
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
/// The legacy survey entry end to end on the real database: an old EMS link and an old ERS (encrypted) link open a
/// survey without sign-in, answers land in the legacy response tables with the link's context, and the host's
/// completion hook is called with the old body. MIS and the hook are faked.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class LegacySurveyEntryApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";
    private static readonly Guid DefaultApplication = Guid.Parse("E4E2E4C7-856E-4881-8C1C-4F90CB01DEDA");
    private static readonly Guid ErsApplication = Guid.Parse("BAB84BB7-FAB3-4A1C-B6FD-7125C9E63500");

    private sealed record Seed(int SurveyId, int Name, int Choice, int Yes, int No, int Center, int Saint);

    [Fact]
    public async Task EmsLink_OpensWithoutSignIn_SavesWithTheLinksContext_AndTellsTheHost()
    {
        var seed = await ArrangeAsync();
        var hook = new RecordingHook();
        using var host = CreateLegacyHost(hook);
        using var anonymous = host.CreateClient();

        string query = "eid=55&pid=900&uid=11&entityid=&gid=&did=9&rid=3&surveyResponseId=&surveyOccurrenceId=&theme=EMS";
        var form = await OpenAsync(anonymous, seed.SurveyId, "plain", query);
        (form.Mode, form.HostTheme, form.Anonymity, form.SurveyResponseId).Should().Be(("Respond", "ems", "No", (int?)null));
        form.Answers.Should().BeEmpty();
        form.Survey.Questions.Select(q => q.QuestionId).Should().Equal(seed.Name, seed.Choice, seed.Center, seed.Saint);
        form.ExternalOptions[seed.Center].Select(o => (o.Value, o.Label))
            .Should().Equal((FakeMisService.Center, "North Center"), (FakeMisService.OtherCenter, "South Center"));
        form.ExternalOptions[seed.Saint].Select(o => (o.Value, o.Label)).Should().Equal((7001, "Swami Atma"), (7002, "Swami Bhakti"));

        var saved = await SaveAsync(anonymous, form.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers =
            [
                new() { QuestionId = seed.Name, Value = "Asha" },
                new() { QuestionId = seed.Choice, ResponseId = seed.Yes },
                new() { QuestionId = seed.Center, ResponseId = FakeMisService.Center }
            ]
        });
        (saved.Created, saved.Completion).Should().Be((true, SurveyCompletionStates.Delivered));

        // The legacy columns, as the old page wrote them: the position's holder and role, the link's event and department.
        (await ScalarAsync<string>($"""
            SELECT CONCAT([SurveyId], '|', [EventId], '|', [PositionId], '|', [RoleId], '|', [DepartmentId], '|', [CreatedBy], '|',
                          [LastUpdatedBy], '|', [ApplicationId], '|', ISNULL(CAST([PersonId] AS varchar(10)), 'null'), '|', [IsDeleted])
            FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}
            """))
            .Should().Be($"{seed.SurveyId}|55|900|{FakeMisService.PositionRole}|9|{FakeMisService.PositionHolder}|{FakeMisService.PositionHolder}|{DefaultApplication.ToString().ToUpperInvariant()}|null|0");
        (await AnswersAsync(saved.SurveyResponseId)).Should().Be($"{seed.Name}:null:Asha;{seed.Choice}:{seed.Yes}:null;{seed.Center}:{FakeMisService.Center}:null");

        hook.Sent.Should().ContainSingle();
        var (application, payload) = hook.Sent.Single();
        application.Should().Be(DefaultApplication);
        payload.Should().MatchRegex(
            $$"""^\{"EventId":55,"PersonId":null,"SurveyId":{{seed.SurveyId}},"SurveyResponseId":{{saved.SurveyResponseId}},"CompletionDate":"[0-9T:.\-]+Z","CompletionBy":{{FakeMisService.PositionHolder}}\}$""");

        // Opened again (the same link, a new launch): the saved answers show, and a save updates them in place.
        var reopened = await OpenAsync(anonymous, seed.SurveyId, "plain", query);
        reopened.LaunchId.Should().NotBe(form.LaunchId);
        reopened.SurveyResponseId.Should().Be(saved.SurveyResponseId);
        reopened.Answers.Select(a => (a.QuestionId, a.ResponseId, a.Value))
            .Should().Equal((seed.Name, null, "Asha"), (seed.Choice, seed.Yes, null), (seed.Center, FakeMisService.Center, null));

        var updated = await SaveAsync(anonymous, reopened.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = seed.Choice, ResponseId = seed.No }, new() { QuestionId = seed.Saint, ResponseId = 7002 }]
        });
        (updated.SurveyResponseId, updated.Created).Should().Be((saved.SurveyResponseId, false));
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(1);
        (await AnswersAsync(saved.SurveyResponseId))
            .Should().Be($"{seed.Name}:null:Asha;{seed.Choice}:{seed.No}:null;{seed.Center}:{FakeMisService.Center}:null;{seed.Saint}:7002:null");
        hook.Sent.Should().HaveCount(2);
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyCompletionOutbox] WHERE [DeliveredAt] IS NOT NULL AND [Attempts] = 1"))
            .Should().Be(2);

        (await GetAsync<SurveyLaunchFormDto>(anonymous, $"/api/v1/survey-launches/legacy/{form.LaunchId}/form"))
            .SurveyResponseId.Should().Be(saved.SurveyResponseId);
    }

    [Fact]
    public async Task LinkWithoutEventOrOccurrence_LoadsNoSavedResponse_AndASaveAddsItsOwn()
    {
        var seed = await ArrangeAsync();
        using var host = CreateLegacyHost(new RecordingHook());
        using var anonymous = host.CreateClient();

        // Someone answered for event 55.
        var first = await OpenAsync(anonymous, seed.SurveyId, "plain", "eid=55&uid=11");
        var saved = await SaveAsync(anonymous, first.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = seed.Name, Value = "Asha" }]
        });

        // A link naming no event or occurrence shows none of it, in either mode (the old page showed that response).
        foreach (string query in new[] { "eid=&uid=12&surveyOccurrenceId=", "eid=&uid=12&isViewOnlyMode=true", "uid=12&prid=11" })
        {
            var form = await OpenAsync(anonymous, seed.SurveyId, "plain", query);
            form.SurveyResponseId.Should().BeNull(query);
            form.Answers.Should().BeEmpty(query);
        }

        // Its save adds a response of its own and leaves the other one alone.
        var unnamed = await OpenAsync(anonymous, seed.SurveyId, "plain", "eid=&uid=12");
        var added = await SaveAsync(anonymous, unnamed.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = seed.Name, Value = "Bhavin" }]
        });
        added.Created.Should().BeTrue();
        added.SurveyResponseId.Should().NotBe(saved.SurveyResponseId);
        (await AnswersAsync(saved.SurveyResponseId)).Should().Be($"{seed.Name}:null:Asha");

        // The event's own link still finds its response.
        (await OpenAsync(anonymous, seed.SurveyId, "plain", "eid=55&uid=11")).SurveyResponseId.Should().Be(saved.SurveyResponseId);
    }

    [Fact]
    public async Task ErsLink_IsDecrypted_ViewOnlyRefusesSaves_AndBadInputIsRefused()
    {
        var seed = await ArrangeAsync();
        var hook = new RecordingHook();
        using var host = CreateLegacyHost(hook);
        using var anonymous = host.CreateClient();

        // As ers-api builds it: the whole query encrypted, then lower-cased by the reader.
        string query = $"eid=77&pid=&uid=8801&entityid=&gid=&did=&rid=&surveyResponseId=&surveyOccurrenceId=&prid=8802&peid=31&aid={ErsApplication}&isViewOnlyMode=true";
        string cipher = LegacySurveyQuery.Encrypt(query, Key);
        var form = await OpenAsync(anonymous, seed.SurveyId, "encrypted", cipher);
        (form.Mode, form.HostTheme, form.SurveyResponseId).Should().Be(("View", (string?)null, (int?)null));
        form.ExternalOptions[seed.Center].Should().BeEmpty("no position, no entities to list");

        using (var readOnly = await anonymous.PutAsJsonAsync($"/api/v1/survey-launches/legacy/{form.LaunchId}/response",
            new SaveSurveyLaunchResponseDto { Answers = [new() { QuestionId = seed.Name, Value = "x" }] }))
        {
            readOnly.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await readOnly.Content.ReadAsStringAsync()).Should().Contain("read-only");
        }

        var respond = await OpenAsync(anonymous, seed.SurveyId, "encrypted", LegacySurveyQuery.Encrypt(query.Replace("isViewOnlyMode=true", "isViewOnlyMode=false", StringComparison.Ordinal), Key));
        respond.Mode.Should().Be("Respond");
        var saved = await SaveAsync(anonymous, respond.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = seed.Name, Value = "Ravi" }]
        });
        saved.Completion.Should().Be(SurveyCompletionStates.Delivered);
        (await ScalarAsync<string>($"""
            SELECT CONCAT([EventId], '|', [CreatedBy], '|', [PersonId], '|', [PersonEntityId], '|', [ApplicationId])
            FROM [dbo].[SurveyResponse] WHERE [SurveyResponseId] = {saved.SurveyResponseId}
            """)).Should().Be($"77|8801|8802|31|{ErsApplication.ToString().ToUpperInvariant()}");
        hook.Sent.Single().Application.Should().Be(ErsApplication);
        hook.Sent.Single().Payload.Should().Contain("\"PersonId\":8802").And.Contain("\"CompletionBy\":8801");

        // A wrong key, an answer to another survey's question, an option of another question, a missing launch.
        await ExpectAsync(anonymous, HttpMethod.Post, "/api/v1/survey-launches/legacy",
            new CreateLegacySurveyLaunchDto { SurveyId = seed.SurveyId, Format = "encrypted", Query = LegacySurveyQuery.Encrypt(query, Convert.ToBase64String(new byte[32])) },
            HttpStatusCode.BadRequest, "could not be read");
        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/survey-launches/legacy/{respond.LaunchId}/response",
            new SaveSurveyLaunchResponseDto { Answers = [new() { QuestionId = 999_999, Value = "x" }] },
            HttpStatusCode.BadRequest, "not in this survey");
        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/survey-launches/legacy/{respond.LaunchId}/response",
            new SaveSurveyLaunchResponseDto { Answers = [new() { QuestionId = seed.Choice, ResponseId = 999_999 }] },
            HttpStatusCode.BadRequest, "not a choice");
        await ExpectAsync(anonymous, HttpMethod.Get, $"/api/v1/survey-launches/legacy/{Guid.NewGuid()}/form", null, HttpStatusCode.NotFound, "not found");
        await ExpectAsync(anonymous, HttpMethod.Post, "/api/v1/survey-launches/legacy",
            new CreateLegacySurveyLaunchDto { SurveyId = 999_999, Format = "plain", Query = "uid=1" }, HttpStatusCode.NotFound, "Survey");
    }

    [Fact]
    public async Task HostDown_LeavesTheCompletionPending_AndEntryOff_AnswersNotFound()
    {
        var seed = await ArrangeAsync();
        var hook = new RecordingHook { Fail = true };
        using var host = CreateLegacyHost(hook);
        using var anonymous = host.CreateClient();

        var form = await OpenAsync(anonymous, seed.SurveyId, "plain", "eid=5&uid=12");
        var saved = await SaveAsync(anonymous, form.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = seed.Name, Value = "Later" }]
        });
        saved.Completion.Should().Be(SurveyCompletionStates.Pending);
        (await ScalarAsync<string>("""
            SELECT CONCAT([Attempts], '|', IIF([DeliveredAt] IS NULL, 'pending', 'delivered'), '|', IIF([NextAttemptAt] > SYSUTCDATETIME(), 'later', 'now'))
            FROM [dbo].[SurveyCompletionOutbox]
            """)).Should().Be("1|pending|later");

        // Off explicitly: appsettings.json may turn the entry on for local runs.
        using var off = CreateHost(Factory).WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["LegacySurveyEntry:Enabled"] = "false" })));
        using var offClient = off.CreateClient();
        await ExpectAsync(offClient, HttpMethod.Post, "/api/v1/survey-launches/legacy",
            new CreateLegacySurveyLaunchDto { SurveyId = seed.SurveyId, Format = "plain", Query = "uid=1" }, HttpStatusCode.NotFound, "Survey");
        await ExpectAsync(offClient, HttpMethod.Get, $"/api/v1/survey-launches/legacy/{form.LaunchId}/form", null, HttpStatusCode.NotFound, "not found");
    }

    [Fact]
    public async Task AnswerThatFailsItsPattern_IsRefused_AndNothingIsSaved()
    {
        var seed = await ArrangeAsync();
        int expression = await InsertAsync(
            "INSERT INTO [dbo].[RegularExpression] ([Name], [Pattern], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Letters', N'^[A-Za-z]+$', N'Letters only.', 0, 1, 1)");
        await InsertAsync($"""
            INSERT INTO [dbo].[SurveyTemplateRegularExpression]
                ([SurveyTemplateId], [RegularExpressionId], [ValidationMessage], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            SELECT [SurveyTemplateId], {expression}, N'Use letters only.', 0, 1, 1
            FROM [dbo].[SurveyTemplate] WHERE [SurveyId] = {seed.SurveyId} AND [QuestionId] = {seed.Name}
            """);
        using var host = CreateLegacyHost(new RecordingHook());
        using var anonymous = host.CreateClient();
        var form = await OpenAsync(anonymous, seed.SurveyId, "plain", "eid=55&uid=11");

        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/survey-launches/legacy/{form.LaunchId}/response",
            new SaveSurveyLaunchResponseDto { Answers = [new() { QuestionId = seed.Name, Value = "R2D2" }] },
            HttpStatusCode.BadRequest, "Use letters only.");
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(0);

        await SaveAsync(anonymous, form.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = seed.Name, Value = "Ravi" }]
        });
    }

    [Fact]
    public async Task AnswerNotInItsTypesFormat_IsRefused_AndTheTypesSettingsReachTheForm()
    {
        var seed = await ArrangeAsync();
        int currency = await InsertCodeAsync("QuestionTypeId", QuestionTypeNames.Currency);
        int amount = await InsertQuestionAsync("Donation", currency);
        await ScalarAsync<int>(
            $"UPDATE [dbo].[Question] SET [Settings] = N'{{\"decimalPlaces\":0,\"currencyCode\":\"INR\"}}' WHERE [QuestionId] = {amount}; SELECT 1");
        using (var host = CreateHost(Factory))
        {
            using var client = host.CreateClient();
            client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
            await PostAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"/api/v1/surveys/{seed.SurveyId}/questions", "launch-currency",
                new AddSurveyQuestionsDto { QuestionIds = [amount] });
        }

        using var legacy = CreateLegacyHost(new RecordingHook());
        using var anonymous = legacy.CreateClient();
        var form = await OpenAsync(anonymous, seed.SurveyId, "plain", "eid=56&uid=11");
        form.Survey.Questions.Single(q => q.QuestionId == amount).Settings
            .Should().Be(new QuestionSettingsDto { DecimalPlaces = 0, CurrencyCode = "INR" });

        await ExpectAsync(anonymous, HttpMethod.Put, $"/api/v1/survey-launches/legacy/{form.LaunchId}/response",
            new SaveSurveyLaunchResponseDto { Answers = [new() { QuestionId = amount, Value = "12.50" }] },
            HttpStatusCode.BadRequest, "Enter a whole number.");
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyResponse] WHERE [SurveyId] = {seed.SurveyId}")).Should().Be(0);

        await SaveAsync(anonymous, form.LaunchId, new SaveSurveyLaunchResponseDto
        {
            Answers = [new() { QuestionId = amount, Value = "1200" }]
        });
    }

    private WebApplicationFactory<GSS.Api.Program> CreateLegacyHost(RecordingHook hook)
    {
        return CreateHost(Factory).WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["LegacySurveyEntry:Enabled"] = "true",
                ["LegacySurveyEntry:SecretKey"] = Key
            }));
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<ISurveyCallbackService>();
                services.AddSingleton<ISurveyCallbackService>(hook);
            });
        });
    }

    private async Task<Seed> ArrangeAsync()
    {
        await ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Event");
        int anonymity = await InsertCodeAsync("SurveyAnonymousTypeId", "No");
        int textBox = await InsertCodeAsync("QuestionTypeId", "Text Box");
        int dropDown = await InsertCodeAsync("QuestionTypeId", "Drop Down");
        int center = await InsertCodeAsync("QuestionTypeId", "Center Drop Down");
        int saint = await InsertCodeAsync("QuestionTypeId", "Pujya Saint Name Drop Down");
        int name = await InsertQuestionAsync("First Name", textBox);
        int choice = await InsertQuestionAsync("Attending", dropDown);
        int centerQuestion = await InsertQuestionAsync("Center", center);
        int saintQuestion = await InsertQuestionAsync("Saint", saint);
        int yes = await InsertResponseAsync(choice, "Yes", 1);
        int no = await InsertResponseAsync(choice, "No", 2);

        using var host = CreateHost(Factory);
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", "launch-survey", new CreateSurveyDto
        {
            Name = "Event feedback",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = subType,
            SurveyAssignmentTypeId = assignment,
            SurveyAnonymousTypeId = anonymity
        });
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(client, $"/api/v1/surveys/{survey.SurveyId}/questions", "launch-questions",
            new AddSurveyQuestionsDto { QuestionIds = [name, choice, centerQuestion, saintQuestion] });
        return new Seed(survey.SurveyId, name, choice, yes, no, centerQuestion, saintQuestion);
    }

    private static async Task<int> InsertResponseAsync(int questionId, string text, int order)
    {
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'{text}', {Department}, 0, 1, 1)");
        await InsertAsync(
            $"INSERT INTO [dbo].[QuestionResponse] ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({questionId}, {response}, {order}, 0, 1, 1)");
        return response;
    }

    private static async Task<SurveyLaunchFormDto> OpenAsync(HttpClient client, int surveyId, string format, string query)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/survey-launches/legacy",
            new CreateLegacySurveyLaunchDto { SurveyId = surveyId, Format = format, Query = query });
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<SurveyLaunchFormDto>>())!.Data!;
    }

    private static async Task<SurveyLaunchSavedDto> SaveAsync(HttpClient client, Guid launchId, SaveSurveyLaunchResponseDto body)
    {
        using var response = await client.PutAsJsonAsync($"/api/v1/survey-launches/legacy/{launchId}/response", body);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<Response<SurveyLaunchSavedDto>>())!.Data!;
    }

    private static async Task ExpectAsync(HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode status, string text)
    {
        using HttpRequestMessage request = new(method, url) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        using var response = await client.SendAsync(request);
        string content = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, content);
        content.Should().Contain(text);
    }

    /// <summary>The saved answers as "question:option:value;...", by question.</summary>
    private static Task<string> AnswersAsync(int surveyResponseId)
    {
        return ScalarAsync<string>($"""
            SELECT STRING_AGG(CONCAT([QuestionId], ':', ISNULL(CAST([ResponseId] AS varchar(10)), 'null'), ':', ISNULL([Value], 'null')), ';')
                WITHIN GROUP (ORDER BY [QuestionId])
            FROM [dbo].[SurveyResponseAnswer] WHERE [SurveyResponseId] = {surveyResponseId} AND [IsDeleted] = 0
            """);
    }

    /// <summary>A host hook for the default and the ERS application that records what it receives.</summary>
    private sealed class RecordingHook : ISurveyCallbackService
    {
        public bool Fail { get; init; }

        public ConcurrentQueue<(Guid Application, string Payload)> Queue { get; } = new();

        public IReadOnlyList<(Guid Application, string Payload)> Sent => [.. Queue];

        public bool IsConfigured(Guid applicationId) => applicationId == DefaultApplication || applicationId == ErsApplication;

        public Task SendAsync(Guid applicationId, string payloadJson, CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                throw new GSS.Core.Exceptions.ExternalServiceException(
                    "SurveyCallbackService", GSS.Core.Exceptions.ExternalServiceFailure.Unavailable, "Host is down.");
            }

            Queue.Enqueue((applicationId, payloadJson));
            return Task.CompletedTask;
        }
    }
}
