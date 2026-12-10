using System.Globalization;
using System.Text;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.Infrastructure.Services.Export;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using CoreMisService = GSS.Core.Interfaces.Services.IMisService;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyResponseExportServiceTests
{
    private const int SurveyId = 5;
    private const int Caller = 7001;
    private const int Named = 1;
    private const int Anonymous = 2;

    private static readonly DateTime Now = new(2026, 12, 8, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Saved = new(2026, 12, 1, 9, 30, 0, DateTimeKind.Unspecified);

    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyQuestionService> _questions = new();
    private readonly Mock<ISurveyResponseExportRepository> _exports = new();
    private readonly Mock<ISurveyResponseBrowseRepository> _browse = new();
    private readonly Mock<CoreMisService> _mis = new();
    private readonly Mock<IUserContext> _user = new();
    private readonly List<IReadOnlyList<int>> _misCalls = [];
    private readonly ManualTimeProvider _clock = new(new DateTimeOffset(Now));
    private readonly SurveyResponseExportService _service;

    public SurveyResponseExportServiceTests()
    {
        UseSurvey(Named);
        _surveys.Setup(s => s.GetLookupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyLookupsDto
        {
            AnonymousTypes = [new SurveyCodeDto { CodeId = Named, Name = "No" }, new SurveyCodeDto { CodeId = Anonymous, Name = "Yes" }]
        });
        UseQuestions(new SurveyQuestionDto { QuestionId = 11, Name = "Comments", QuestionTypeName = "Text Box" });
        _exports.Setup(r => r.GetAnswersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _exports.Setup(r => r.GetOptionNamesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, string>());
        _browse.Setup(r => r.GetEntityNamesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, string>());
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) =>
            {
                _misCalls.Add(ids);
                return [.. ids.Select(id => new MisPersonModel { PersonId = id, FirstName = "P", LastName = id.ToString(CultureInfo.InvariantCulture) })];
            });
        _user.Setup(u => u.GetUserId()).Returns(Caller.ToString(CultureInfo.InvariantCulture));
        _service = new SurveyResponseExportService(
            _surveys.Object, _questions.Object, _exports.Object, _browse.Object, _mis.Object, new TableFileWriterFactory(),
            _user.Object, _clock, NullLogger<SurveyResponseExportService>.Instance);
    }

    [Fact]
    public async Task ExportNow_MissingSurvey_IsNotFound()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());

        (await _service.ExportNowAsync(SurveyId, ExportFormats.Csv)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task ExportNow_AboveTheLimit_IsAConflict_AndBuildsNothing()
    {
        UseCount(ISurveyResponseExportService.DownloadNowLimit + 1);

        var result = await _service.ExportNowAsync(SurveyId, ExportFormats.Csv);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Contain("5,000").And.Contain("background");
        _exports.Verify(r => r.GetResponsesAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExportNow_WritesARowPerResponse_NamedFromMis()
    {
        UseResponses(Row(31, createdBy: 7001, personId: 7002, entity: "North"), Row(32, createdBy: 7003));
        _exports.Setup(r => r.GetAnswersAsync(It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 31, 32 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Answer(31, 11, "More seating"), Answer(31, 11, "second row ignored"), Answer(32, 11, "=cmd")]);

        var file = (await _service.ExportNowAsync(SurveyId, ExportFormats.Csv)).Value;

        file.FileName.Should().Be("Pulse_ survey - responses - 2026-12-08.csv");
        file.ContentType.Should().Be("text/csv; charset=utf-8");
        Lines(file).Should().Equal(
            "#,Submitted (UTC),Last changed (UTC),Name,For,Entity,Comments",
            "1,2026-12-01 09:30:00,2026-12-01 09:30:00,P 7001,P 7002,North,More seating",
            "2,2026-12-01 09:30:00,2026-12-01 09:30:00,P 7003,,,'=cmd");
    }

    [Fact]
    public async Task ExportNow_Anonymous_NamesNoOne_AndAsksMisNothing()
    {
        UseSurvey(Anonymous);
        UseResponses(Row(31, createdBy: 7001, personId: 7002, entity: "North"));

        var file = (await _service.ExportNowAsync(SurveyId, ExportFormats.Csv)).Value;

        Lines(file)[1].Should().Be("1,2026-12-01,2026-12-01,Anonymous,,,");
        _mis.Verify(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ExportNow_ReadsAnswersInBatches_AndAsksMisOncePerPerson()
    {
        UseResponses([.. Enumerable.Range(1, 1_201).Select(i => Row(i, createdBy: 7000 + (i % 3)))]);

        var file = (await _service.ExportNowAsync(SurveyId, ExportFormats.Csv)).Value;

        Lines(file).Should().HaveCount(1_202);
        _exports.Verify(r => r.GetAnswersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
        _misCalls.SelectMany(ids => ids).Should().OnlyHaveUniqueItems().And.BeEquivalentTo([7000, 7001, 7002]);
    }

    [Fact]
    public async Task ExportNow_NamesOptionsTheQuestionsNoLongerList()
    {
        UseQuestions(new SurveyQuestionDto
        {
            QuestionId = 12,
            Name = "Hall",
            QuestionTypeName = "Drop Down",
            Responses = [new SurveyResponseOptionDto { ResponseId = 1, Name = "Main" }]
        });
        UseResponses(Row(31, createdBy: 7001), Row(32, createdBy: 7001));
        _exports.Setup(r => r.GetAnswersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Answer(31, 12, null, responseId: 1), Answer(32, 12, null, responseId: 9)]);
        _exports.Setup(r => r.GetOptionNamesAsync(It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 9 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, string> { [9] = "Old hall" });

        var lines = Lines((await _service.ExportNowAsync(SurveyId, ExportFormats.Csv)).Value);

        lines[1].Should().EndWith(",Main");
        lines[2].Should().EndWith(",Old hall");
    }

    [Fact]
    public async Task ExportNow_MisDown_Throws_AndGivesNoFile()
    {
        UseResponses(Row(31, createdBy: 7001));
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceException("MIS", ExternalServiceFailure.Unavailable, "down"));

        var act = () => _service.ExportNowAsync(SurveyId, ExportFormats.Csv);

        await act.Should().ThrowAsync<ExternalServiceException>();
    }

    [Fact]
    public async Task ExportNow_Xlsx_IsAWorkbook()
    {
        UseResponses(Row(31, createdBy: 7001));

        var file = (await _service.ExportNowAsync(SurveyId, ExportFormats.Xlsx)).Value;

        file.FileName.Should().EndWith(".xlsx");
        file.ContentType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        file.Content.Take(2).Should().Equal((byte)'P', (byte)'K');
    }

    [Fact]
    public async Task Queue_AddsAQueuedExportOfTheCaller()
    {
        UseCount(12);
        _exports.Setup(r => r.AddAsync(It.IsAny<SurveyResponseExportRecord>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyResponseExportRecord e, CancellationToken _) =>
            {
                e.SurveyResponseExportId = 40;
                return e;
            });

        var export = (await _service.QueueAsync(SurveyId, ExportFormats.Xlsx)).Value;

        export.Should().Be(new SurveyExportDto
        {
            ExportId = 40,
            Format = ExportFormats.Xlsx,
            Status = SurveyResponseExportStatus.Queued,
            RequestedAt = Now,
            ExpiresAt = Now.AddDays(7)
        });
        _exports.Verify(r => r.AddAsync(
            It.Is<SurveyResponseExportRecord>(e => e.SurveyId == SurveyId && e.RequestedBy == Caller && e.NextAttemptAt == Now),
            It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task Queue_WithOnePending_ReturnsIt_InsteadOfAnother()
    {
        UseCount(12);
        _exports.Setup(r => r.FindPendingAsync(SurveyId, Caller, ExportFormats.Csv, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Record(40, SurveyResponseExportStatus.Running));

        (await _service.QueueAsync(SurveyId, ExportFormats.Csv)).Value.ExportId.Should().Be(40);
        _exports.Verify(r => r.AddAsync(It.IsAny<SurveyResponseExportRecord>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Queue_AboveTheBackgroundLimit_IsAConflict()
    {
        UseCount(ISurveyResponseExportService.BackgroundLimit + 1);

        (await _service.QueueAsync(SurveyId, ExportFormats.Csv)).IsConflict.Should().BeTrue();
    }

    [Fact]
    public async Task Queue_MissingSurvey_IsNotFound()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());

        (await _service.QueueAsync(SurveyId, ExportFormats.Csv)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task List_GivesTheCallersExports_AndTheLimits()
    {
        UseCount(12);
        var ready = Record(41, SurveyResponseExportStatus.Ready);
        ready.FileName = "f.csv";
        ready.ResponseCount = 12;
        ready.CompletedAt = Now;
        _exports.Setup(r => r.ListAsync(SurveyId, Caller, Now, It.IsAny<CancellationToken>())).ReturnsAsync([ready]);

        var list = (await _service.ListAsync(SurveyId)).Value;

        list.ResponseCount.Should().Be(12);
        list.DownloadNowLimit.Should().Be(5_000);
        list.BackgroundLimit.Should().Be(100_000);
        list.Exports.Should().Equal(new SurveyExportDto
        {
            ExportId = 41,
            Format = ExportFormats.Csv,
            Status = SurveyResponseExportStatus.Ready,
            RequestedAt = Now,
            CompletedAt = Now,
            ResponseCount = 12,
            FileName = "f.csv",
            ExpiresAt = Now.AddDays(7)
        });
    }

    [Fact]
    public async Task GetFile_OfTheCaller_IsTheStoredFile_ElseNotFound()
    {
        _exports.Setup(r => r.GetFileAsync(41, SurveyId, Caller, Now, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResponseExportFile("f.xlsx", ExportFormats.Xlsx, [1, 2]));

        var file = (await _service.GetFileAsync(SurveyId, 41)).Value;

        file.FileName.Should().Be("f.xlsx");
        file.ContentType.Should().Be(ExportFormats.ContentType(ExportFormats.Xlsx));
        file.Content.Should().Equal(1, 2);
        (await _service.GetFileAsync(SurveyId, 42)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task RunDue_ClaimsBuildsAndStoresOneExport()
    {
        UseResponses(Row(31, createdBy: 7001));
        UseDue(Record(40, SurveyResponseExportStatus.Queued), Record(41, SurveyResponseExportStatus.Queued));
        UseClaim(40, true);
        SurveyResponseExportFile? stored = null;
        _exports.Setup(r => r.CompleteAsync(40, It.IsAny<SurveyResponseExportFile>(), 1, Now, It.IsAny<CancellationToken>()))
            .Callback((int _, SurveyResponseExportFile f, int _, DateTime _, CancellationToken _) => stored = f)
            .Returns(Task.CompletedTask);

        (await _service.RunDueAsync()).Should().Be(1);

        stored!.FileName.Should().Be("Pulse_ survey - responses - 2026-12-08.csv");
        Encoding.UTF8.GetString(stored.Content).Should().Contain("P 7001");
        _exports.Verify(r => r.TryClaimAsync(40, Now, Now.AddMinutes(15), It.IsAny<CancellationToken>()));
        _exports.Verify(r => r.TryClaimAsync(41, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunDue_ClaimedByAnotherPod_TakesTheNext()
    {
        UseResponses(Row(31, createdBy: 7001));
        UseDue(Record(40, SurveyResponseExportStatus.Queued), Record(41, SurveyResponseExportStatus.Queued));
        UseClaim(40, false);
        UseClaim(41, true);

        (await _service.RunDueAsync()).Should().Be(1);

        _exports.Verify(r => r.CompleteAsync(41, It.IsAny<SurveyResponseExportFile>(), 1, Now, It.IsAny<CancellationToken>()));
        _exports.Verify(r => r.CompleteAsync(40, It.IsAny<SurveyResponseExportFile>(), It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunDue_Nothing_IsZero()
    {
        UseDue();

        (await _service.RunDueAsync()).Should().Be(0);
    }

    [Fact]
    public async Task RunDue_Failure_IsTriedAgainInAMinute()
    {
        UseResponses(Row(31, createdBy: 7001));
        UseDue(Record(40, SurveyResponseExportStatus.Queued, attempts: 0));
        UseClaim(40, true);
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceException("MIS", ExternalServiceFailure.Unavailable, "down"));

        (await _service.RunDueAsync()).Should().Be(1);

        _exports.Verify(r => r.RecordFailureAsync(40, 1, "MIS could not be reached.", Now.AddMinutes(1), null, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task RunDue_SlowFailure_IsTriedAgainAMinuteAfterItFailed_NotAfterItStarted()
    {
        UseResponses(Row(31, createdBy: 7001));
        UseDue(Record(40, SurveyResponseExportStatus.Queued, attempts: 0));
        UseClaim(40, true);
        var failedAt = Now.AddMinutes(10);
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _clock.UtcNow = new DateTimeOffset(failedAt))
            .ThrowsAsync(new ExternalServiceException("MIS", ExternalServiceFailure.Timeout, "slow"));

        await _service.RunDueAsync();

        _exports.Verify(r => r.RecordFailureAsync(40, 1, "MIS could not be reached.", failedAt.AddMinutes(1), null, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task RunDue_SlowFailureOnTheLastAttempt_FailsAtTheTimeItFailed()
    {
        UseResponses(Row(31, createdBy: 7001));
        UseDue(Record(40, SurveyResponseExportStatus.Queued, attempts: 2));
        UseClaim(40, true);
        var failedAt = Now.AddMinutes(10);
        _exports.Setup(r => r.GetAnswersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _clock.UtcNow = new DateTimeOffset(failedAt))
            .ThrowsAsync(new InvalidOperationException("secret detail"));

        await _service.RunDueAsync();

        _exports.Verify(r => r.RecordFailureAsync(40, 3, "The export could not be built.", failedAt.AddMinutes(1), failedAt, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task RunDue_FailureOnTheLastAttempt_FailsForGood()
    {
        UseResponses(Row(31, createdBy: 7001));
        UseDue(Record(40, SurveyResponseExportStatus.Queued, attempts: 2));
        UseClaim(40, true);
        _exports.Setup(r => r.GetAnswersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("secret detail"));

        await _service.RunDueAsync();

        _exports.Verify(r => r.RecordFailureAsync(40, 3, "The export could not be built.", Now.AddMinutes(1), Now, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task RunDue_LeaseRanOutAfterTheLastAttempt_FailsWithoutBuilding()
    {
        UseDue(Record(40, SurveyResponseExportStatus.Running, attempts: 3));
        UseClaim(40, true);

        await _service.RunDueAsync();

        _exports.Verify(r => r.RecordFailureAsync(40, 4, "The export stopped 3 times.", Now, Now, It.IsAny<CancellationToken>()));
        _exports.Verify(r => r.GetResponsesAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RunDue_SurveyDeletedSinceQueued_FailsForGood()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());
        UseDue(Record(40, SurveyResponseExportStatus.Queued));
        UseClaim(40, true);

        await _service.RunDueAsync();

        _exports.Verify(r => r.RecordFailureAsync(40, 1, "The survey no longer exists.", Now, Now, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task DeleteExpired_DeletesWhatExpiredByNow()
    {
        _exports.Setup(r => r.DeleteExpiredAsync(Now, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(3);

        (await _service.DeleteExpiredAsync()).Should().Be(3);
    }

    private void UseSurvey(int anonymity)
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDto>.Success(new SurveyDto { SurveyId = SurveyId, Name = "Pulse/ survey", SurveyAnonymousTypeId = anonymity }));
    }

    private void UseQuestions(params SurveyQuestionDto[] questions)
    {
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success(questions));
    }

    private void UseCount(int count)
    {
        _exports.Setup(r => r.CountResponsesAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(count);
    }

    private void UseResponses(params SurveyResponseRow[] rows)
    {
        UseCount(rows.Length);
        _exports.Setup(r => r.GetResponsesAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(rows);
    }

    private void UseDue(params SurveyResponseExportRecord[] exports)
    {
        _exports.Setup(r => r.GetDueAsync(Now, It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(exports);
    }

    private void UseClaim(int exportId, bool claimed)
    {
        _exports.Setup(r => r.TryClaimAsync(exportId, Now, Now.AddMinutes(15), It.IsAny<CancellationToken>())).ReturnsAsync(claimed);
    }

    private static SurveyResponseExportRecord Record(int id, string status, int attempts = 0)
    {
        return new SurveyResponseExportRecord
        {
            SurveyResponseExportId = id,
            SurveyId = SurveyId,
            Format = ExportFormats.Csv,
            Status = status,
            RequestedBy = Caller,
            RequestedAt = Now,
            Attempts = attempts,
            NextAttemptAt = Now,
            ExpiresAt = Now.AddDays(7)
        };
    }

    private static SurveyResponseRow Row(int id, int createdBy, int? personId = null, string? entity = null)
    {
        return new SurveyResponseRow { SurveyResponseId = id, CreatedBy = createdBy, PersonId = personId, EntityName = entity, Created = Saved, LastUpdated = Saved };
    }

    private static SurveyResponseAnswerRecord Answer(int surveyResponseId, int questionId, string? value, int? responseId = null)
    {
        return new SurveyResponseAnswerRecord { SurveyResponseId = surveyResponseId, QuestionId = questionId, Value = value, ResponseId = responseId };
    }

    private static string[] Lines(SurveyExportFileDto file)
    {
        string text = Encoding.UTF8.GetString(file.Content);
        return text.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }
}
