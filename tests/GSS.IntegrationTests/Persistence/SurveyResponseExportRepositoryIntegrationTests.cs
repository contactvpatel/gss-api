using FluentAssertions;
using GSS.Core.Models;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.Persistence;

/// <summary>What an export reads from the legacy response tables, and the background exports, on the real database.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyResponseExportRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private static readonly DateTime Saved = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);

    private sealed record Seed(SurveyResponseExportRepository Repository, int Survey, int OtherSurvey);

    [Fact]
    public async Task GetResponses_ListsActiveResponsesInArrivalOrder_WithEntity()
    {
        var seed = await ArrangeAsync();
        int center = await InsertAsync(
            "INSERT INTO [dbo].[MisEntity] ([DivisionId], [EntityStructureId], [EntityName], [DivisionGeoLevelId], [IsActive]) VALUES (1, 1, 'North Center', 1, 1)");
        int first = await InsertResponseAsync(seed.Survey, createdBy: 7001, entityId: center);
        await InsertResponseAsync(seed.Survey, deleted: true);
        await InsertResponseAsync(seed.OtherSurvey);
        int second = await InsertResponseAsync(seed.Survey, createdBy: 7002, personId: 7001);

        var rows = await seed.Repository.GetResponsesAsync(seed.Survey);

        rows.Select(r => (r.SurveyResponseId, r.CreatedBy, r.PersonId, r.EntityName))
            .Should().Equal((first, 7001, null, "North Center"), (second, 7002, 7001, null));
        rows[0].Created.Should().Be(Saved);
        (await seed.Repository.CountResponsesAsync(seed.Survey)).Should().Be(2);
    }

    [Fact]
    public async Task GetAnswers_ReturnsActiveAnswersOfTheResponses_InOrder()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Comments", await InsertCodeAsync("QuestionTypeId", "Text Box"));
        int a = await InsertResponseAsync(seed.Survey);
        int b = await InsertResponseAsync(seed.Survey);
        int c = await InsertResponseAsync(seed.Survey);
        await InsertAnswerAsync(b, question, "b1");
        await InsertAnswerAsync(a, question, "a1");
        await InsertAnswerAsync(a, question, "gone", deleted: true);
        await InsertAnswerAsync(c, question, "c1");
        // 10+ IDs go as one STRING_SPLIT parameter.
        int[] ids = [a, b, .. Enumerable.Range(100_000, 10)];

        var answers = await seed.Repository.GetAnswersAsync(ids);

        answers.Select(x => (x.SurveyResponseId, x.QuestionId, x.Value)).Should().Equal((a, question, "a1"), (b, question, "b1"));
    }

    [Fact]
    public async Task GetOptionNames_IncludesDeletedOptions()
    {
        var seed = await ArrangeAsync();
        int kept = await InsertAsync($"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('Yes', {Department}, 0, 1, 1)");
        int deleted = await InsertAsync($"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('Old', {Department}, 1, 1, 1)");

        var names = await seed.Repository.GetOptionNamesAsync([kept, deleted, deleted + 1000]);

        names.Should().BeEquivalentTo(new Dictionary<int, string> { [kept] = "Yes", [deleted] = "Old" });
    }

    [Fact]
    public async Task Exports_AreAdded_FoundWhilePending_AndListedForTheirRequester()
    {
        var seed = await ArrangeAsync();
        var mine = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));
        var newer = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Xlsx));
        await seed.Repository.AddAsync(Export(seed.Survey, 7002, ExportFormats.Csv));
        await seed.Repository.AddAsync(Export(seed.OtherSurvey, 7001, ExportFormats.Csv));
        await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Xlsx, expiresAt: Now.AddMinutes(-1)));

        (await seed.Repository.FindPendingAsync(seed.Survey, 7001, ExportFormats.Csv))!.SurveyResponseExportId.Should().Be(mine.SurveyResponseExportId);
        (await seed.Repository.FindPendingAsync(seed.Survey, 7003, ExportFormats.Csv)).Should().BeNull();
        var list = await seed.Repository.ListAsync(seed.Survey, 7001, Now);
        list.Select(e => e.SurveyResponseExportId).Should().Equal(newer.SurveyResponseExportId, mine.SurveyResponseExportId);
        list[1].Status.Should().Be(SurveyResponseExportStatus.Queued);
        list[1].RequestedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Claim_OnlyOnce_UntilTheLeaseRunsOut()
    {
        var seed = await ArrangeAsync();
        var export = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));
        int id = export.SurveyResponseExportId;

        (await seed.Repository.GetDueAsync(Now, 10)).Select(e => e.SurveyResponseExportId).Should().Equal(id);
        (await seed.Repository.TryClaimAsync(id, Now, Now.AddMinutes(15))).Should().BeTrue();
        (await seed.Repository.TryClaimAsync(id, Now, Now.AddMinutes(15))).Should().BeFalse("another pod claimed it");
        (await seed.Repository.GetDueAsync(Now.AddMinutes(1), 10)).Should().BeEmpty();

        var expired = await seed.Repository.GetDueAsync(Now.AddMinutes(16), 10);
        expired.Single().Status.Should().Be(SurveyResponseExportStatus.Running);
        expired.Single().Attempts.Should().Be(1);
        (await seed.Repository.TryClaimAsync(id, Now.AddMinutes(16), Now.AddMinutes(31))).Should().BeTrue("its lease ran out");
        (await seed.Repository.GetDueAsync(Now.AddMinutes(40), 10)).Single().Attempts.Should().Be(2);
    }

    [Fact]
    public async Task Complete_StoresTheFile_ForItsRequesterOnly_UntilItExpires()
    {
        var seed = await ArrangeAsync();
        var export = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));
        int id = export.SurveyResponseExportId;
        await seed.Repository.TryClaimAsync(id, Now, Now.AddMinutes(15));
        byte[] content = [1, 2, 3, 4];

        await seed.Repository.CompleteAsync(id, new SurveyResponseExportFile("Pulse - responses.csv", ExportFormats.Csv, content), 12, Now.AddMinutes(1));

        var file = await seed.Repository.GetFileAsync(id, seed.Survey, 7001, Now);
        file.Should().BeEquivalentTo(new SurveyResponseExportFile("Pulse - responses.csv", ExportFormats.Csv, content));
        (await seed.Repository.GetFileAsync(id, seed.Survey, 7002, Now)).Should().BeNull();
        (await seed.Repository.GetFileAsync(id, seed.OtherSurvey, 7001, Now)).Should().BeNull();
        (await seed.Repository.GetFileAsync(id, seed.Survey, 7001, Now.AddDays(8))).Should().BeNull();
        var listed = (await seed.Repository.ListAsync(seed.Survey, 7001, Now)).Single();
        (listed.Status, listed.ResponseCount, listed.FileName, listed.CompletedAt)
            .Should().Be((SurveyResponseExportStatus.Ready, 12, "Pulse - responses.csv", Now.AddMinutes(1)));
        (await seed.Repository.GetDueAsync(Now.AddDays(1), 10)).Should().BeEmpty();
    }

    [Fact]
    public async Task RecordFailure_QueuesAgain_OrFailsForGood()
    {
        var seed = await ArrangeAsync();
        var export = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));
        int id = export.SurveyResponseExportId;
        await seed.Repository.TryClaimAsync(id, Now, Now.AddMinutes(15));

        (await seed.Repository.RecordFailureAsync(id, attempt: 1, new string('x', 500), Now.AddMinutes(1), failedAtUtc: null)).Should().BeTrue();

        var queued = (await seed.Repository.GetDueAsync(Now.AddMinutes(1), 10)).Single();
        (queued.Status, queued.LastError!.Length).Should().Be((SurveyResponseExportStatus.Queued, 400));
        (await seed.Repository.FindPendingAsync(seed.Survey, 7001, ExportFormats.Csv)).Should().NotBeNull();

        await seed.Repository.TryClaimAsync(id, Now.AddMinutes(1), Now.AddMinutes(16));
        (await seed.Repository.RecordFailureAsync(id, attempt: 2, "MIS is down", Now.AddMinutes(2), failedAtUtc: Now.AddMinutes(2))).Should().BeTrue();

        (await seed.Repository.GetDueAsync(Now.AddDays(1), 10)).Should().BeEmpty();
        var failed = (await seed.Repository.ListAsync(seed.Survey, 7001, Now)).Single();
        (failed.Status, failed.LastError, failed.CompletedAt).Should().Be((SurveyResponseExportStatus.Failed, "MIS is down", Now.AddMinutes(2)));
        (await seed.Repository.FindPendingAsync(seed.Survey, 7001, ExportFormats.Csv)).Should().BeNull();
    }

    [Fact]
    public async Task RecordFailure_OfAnAttemptWhoseLeaseWasTakenOver_ChangesNothing()
    {
        var seed = await ArrangeAsync();
        var export = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));
        int id = export.SurveyResponseExportId;
        await seed.Repository.TryClaimAsync(id, Now, Now.AddMinutes(15));
        await seed.Repository.TryClaimAsync(id, Now.AddMinutes(16), Now.AddMinutes(31));

        (await seed.Repository.RecordFailureAsync(id, attempt: 1, "Stopped late", Now.AddMinutes(17), failedAtUtc: null))
            .Should().BeFalse("attempt 2 holds the export now");

        var running = (await seed.Repository.ListAsync(seed.Survey, 7001, Now)).Single();
        (running.Status, running.Attempts, running.LastError).Should().Be((SurveyResponseExportStatus.Running, 2, (string?)null));
    }

    [Fact]
    public async Task RecordFailure_AfterAnotherAttemptCompleted_KeepsTheFile()
    {
        var seed = await ArrangeAsync();
        var export = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));
        int id = export.SurveyResponseExportId;
        await seed.Repository.TryClaimAsync(id, Now, Now.AddMinutes(15));
        await seed.Repository.TryClaimAsync(id, Now.AddMinutes(16), Now.AddMinutes(31));
        // Attempt 1 outlived its lease and finished; attempt 2 then failed.
        await seed.Repository.CompleteAsync(id, new SurveyResponseExportFile("Pulse - responses.csv", ExportFormats.Csv, [1]), 1, Now.AddMinutes(17));

        (await seed.Repository.RecordFailureAsync(id, attempt: 2, "MIS is down", Now.AddMinutes(18), failedAtUtc: Now.AddMinutes(18)))
            .Should().BeFalse();

        (await seed.Repository.ListAsync(seed.Survey, 7001, Now)).Single().Status.Should().Be(SurveyResponseExportStatus.Ready);
        (await seed.Repository.GetFileAsync(id, seed.Survey, 7001, Now.AddMinutes(19))).Should().NotBeNull();
    }

    [Fact]
    public async Task DeleteExpired_DeletesUpToTheLimit()
    {
        var seed = await ArrangeAsync();
        for (int i = 0; i < 3; i++)
        {
            await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv, expiresAt: Now.AddMinutes(-i - 1)));
        }

        var kept = await seed.Repository.AddAsync(Export(seed.Survey, 7001, ExportFormats.Csv));

        (await seed.Repository.DeleteExpiredAsync(Now, 2)).Should().Be(2);
        (await seed.Repository.DeleteExpiredAsync(Now, 2)).Should().Be(1);
        (await seed.Repository.ListAsync(seed.Survey, 7001, Now.AddDays(-30))).Select(e => e.SurveyResponseExportId)
            .Should().Equal(kept.SurveyResponseExportId);
    }

    private static SurveyResponseExportRecord Export(int surveyId, int requestedBy, string format, DateTime? expiresAt = null)
    {
        return new SurveyResponseExportRecord
        {
            SurveyId = surveyId,
            Format = format,
            Status = SurveyResponseExportStatus.Queued,
            RequestedBy = requestedBy,
            RequestedAt = Now,
            NextAttemptAt = Now,
            ExpiresAt = expiresAt ?? Now.AddDays(7)
        };
    }

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        return new Seed(
            fixture.CreateRepository<SurveyResponseExportRepository>(),
            await InsertSurveyAsync(subType),
            await InsertSurveyAsync(subType));
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 0, 0, 1, 1, 1)");
    }

    private static Task<int> InsertResponseAsync(int surveyId, bool deleted = false, int createdBy = 1, int? personId = null, int? entityId = null)
    {
        static string Sql(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponse]
                ([SurveyId], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy], [PersonId], [EntityId])
            VALUES ({surveyId}, {(deleted ? 1 : 0)}, '{Saved:yyyy-MM-ddTHH:mm:ss}', {createdBy}, '{Saved.AddHours(1):yyyy-MM-ddTHH:mm:ss}', {createdBy},
                {Sql(personId)}, {Sql(entityId)})");
    }

    private static Task<int> InsertAnswerAsync(int responseId, int questionId, string value, bool deleted = false)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponseAnswer] ([SurveyResponseId], [QuestionId], [ResponseId], [Value], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({responseId}, {questionId}, NULL, N'{value}', {(deleted ? 1 : 0)}, 1, 1)");
    }
}
