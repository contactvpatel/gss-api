using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Exceptions;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using CoreMisService = GSS.Core.Interfaces.Services.IMisService;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyResponsesServiceTests
{
    private const int SurveyId = 5;
    private const int Named = 1;
    private const int Anonymous = 2;
    private const int Optional = 3;

    private static readonly DateTime Saved = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Unspecified);

    private readonly Mock<ISurveyService> _surveys = new();
    private readonly Mock<ISurveyQuestionService> _questions = new();
    private readonly Mock<ISurveyResponseBrowseRepository> _browse = new();
    private readonly Mock<ISurveyResponseRepository> _responses = new();
    private readonly Mock<CoreMisService> _mis = new();
    private readonly SurveyResponsesService _service;

    public SurveyResponsesServiceTests()
    {
        UseAnonymity(Named);
        _surveys.Setup(s => s.GetLookupsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyLookupsDto
        {
            AnonymousTypes =
            [
                new SurveyCodeDto { CodeId = Named, Name = "No" },
                new SurveyCodeDto { CodeId = Anonymous, Name = "Yes" },
                new SurveyCodeDto { CodeId = Optional, Name = "Optional" }
            ]
        });
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success([]));
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) =>
                [.. ids.Select(id => new MisPersonModel { PersonId = id, FirstName = "P", LastName = id.ToString(System.Globalization.CultureInfo.InvariantCulture) })]);
        _browse.Setup(r => r.GetEntityNamesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, string>());
        _service = new SurveyResponsesService(
            _surveys.Object, _questions.Object, _browse.Object, _responses.Object, _mis.Object, NullLogger<SurveyResponsesService>.Instance);
    }

    [Fact]
    public async Task GetPage_MissingSurvey_IsNotFound()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());

        var result = await _service.GetPageAsync(SurveyId, 1, 50);

        result.IsNotFound.Should().BeTrue();
        _browse.Verify(r => r.GetPageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPage_NamesRespondentAndSubject()
    {
        UsePage(2, 2, 5, Row(31, createdBy: 7, personId: 9, entity: "North"), Row(32, createdBy: 7, personId: 7));

        var page = (await _service.GetPageAsync(SurveyId, 2, 2)).Value;

        page.Page.Should().Be(2);
        page.PageSize.Should().Be(2);
        page.Total.Should().Be(5);
        page.HasMore.Should().BeTrue();
        page.NamesUnavailable.Should().BeFalse();
        page.Items.Should().Equal(
            Item(31, 3, name: "P 7", subject: "P 9", entity: "North"),
            Item(32, 4, name: "P 7"));
        page.Items[0].Created.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task GetPage_LastPage_HasNoMore()
    {
        UsePage(3, 2, 5, Row(35, createdBy: 7));

        (await _service.GetPageAsync(SurveyId, 3, 2)).Value.HasMore.Should().BeFalse();
    }

    [Fact]
    public async Task GetPage_OptionalSurvey_HidesAnonymousRows_AndNeverSendsTheirIds()
    {
        UseAnonymity(Optional);
        UsePage(1, 50, 2, Row(31, createdBy: 7, entity: "North"), Row(32, createdBy: 8, personId: 8, entity: "South"));

        var page = (await _service.GetPageAsync(SurveyId, 1, 50)).Value;

        page.Items.Should().Equal(
            Item(31, 1, anonymous: true),
            Item(32, 2, name: "P 8", entity: "South"));
        _mis.Verify(m => m.GetPersonProfilesAsync(
            It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 8 })), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetPage_AnonymousSurvey_NoNamesNoEntity_NoMisCall()
    {
        UseAnonymity(Anonymous);
        UsePage(1, 50, 1, Row(31, createdBy: 7, personId: 9, entity: "North"));

        var page = (await _service.GetPageAsync(SurveyId, 1, 50)).Value;

        page.Items.Should().Equal(Item(31, 1, anonymous: true));
        _mis.Verify(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPage_AnonymousRow_GivesTheDayOnly_NamedRowTheTime()
    {
        // A host is told the exact time of an anonymous save with the person, so the time would identify them.
        UseAnonymity(Optional);
        UsePage(1, 50, 2, Row(31, createdBy: 7), Row(32, createdBy: 8, personId: 8));

        var page = (await _service.GetPageAsync(SurveyId, 1, 50)).Value;

        var day = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        page.Items[0].Created.Should().Be(day);
        page.Items[0].LastUpdated.Should().Be(day);
        page.Items[1].Created.Should().Be(new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc));
        page.Items[1].LastUpdated.Should().Be(new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task Get_AnonymousResponse_GivesTheDayOnly()
    {
        UseAnonymity(Anonymous);
        UsePlace(Row(31, createdBy: 7, personId: 7), number: 1, total: 1);
        UseAnswers();

        var detail = (await _service.GetAsync(SurveyId, 31)).Value;

        detail.Created.Should().Be(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
        detail.LastUpdated.Should().Be(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task GetPage_CreatedByZero_NoName_NoMisCall()
    {
        UsePage(1, 50, 1, Row(31, createdBy: 0, entity: "North"));

        var page = (await _service.GetPageAsync(SurveyId, 1, 50)).Value;

        page.Items.Should().Equal(Item(31, 1, entity: "North"));
        _mis.Verify(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetPage_CreatedByZero_WithAPerson_NamesThePersonAsRespondent()
    {
        UsePage(1, 50, 1, Row(31, createdBy: 0, personId: 9, entity: "North"));

        var page = (await _service.GetPageAsync(SurveyId, 1, 50)).Value;

        page.Items.Should().Equal(Item(31, 1, name: "P 9", entity: "North"));
    }

    [Fact]
    public async Task GetPage_MisFails_NamesNullAndFlagged()
    {
        UsePage(1, 50, 1, Row(31, createdBy: 7, entity: "North"));
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ExternalServiceException("MisService", ExternalServiceFailure.Unavailable, "circuit open"));

        var result = await _service.GetPageAsync(SurveyId, 1, 50);

        result.IsSuccess.Should().BeTrue();
        result.Value.NamesUnavailable.Should().BeTrue();
        result.Value.Items.Should().Equal(Item(31, 1, entity: "North"));
    }

    [Fact]
    public async Task Get_UnknownResponse_IsNotFound()
    {
        _browse.Setup(r => r.GetPlaceAsync(SurveyId, 99, It.IsAny<CancellationToken>())).ReturnsAsync((SurveyResponsePlace?)null);

        (await _service.GetAsync(SurveyId, 99)).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task Get_MissingSurvey_IsNotFound()
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<SurveyDto>.NotFound());

        (await _service.GetAsync(SurveyId, 31)).IsNotFound.Should().BeTrue();
        _browse.Verify(r => r.GetPlaceAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Get_GivesAnswersFirstPerQuestion_AndPlace()
    {
        UsePlace(Row(31, createdBy: 7, entity: "North"), number: 2, total: 3, previous: 30, next: 32);
        UseAnswers(
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 1, QuestionId = 10, ResponseId = 100 },
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 2, QuestionId = 11, Value = "hello" },
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 3, QuestionId = 10, ResponseId = 101 });

        var detail = (await _service.GetAsync(SurveyId, 31)).Value;

        detail.SurveyResponseId.Should().Be(31);
        detail.Number.Should().Be(2);
        detail.Total.Should().Be(3);
        detail.PreviousId.Should().Be(30);
        detail.NextId.Should().Be(32);
        detail.Name.Should().Be("P 7");
        detail.EntityName.Should().Be("North");
        detail.LastUpdated.Kind.Should().Be(DateTimeKind.Utc);
        detail.Answers.Should().Equal(
            new SurveyLaunchAnswerDto { QuestionId = 10, ResponseId = 100 },
            new SurveyLaunchAnswerDto { QuestionId = 11, Value = "hello" });
        detail.ExternalOptions.Should().BeEmpty();
    }

    [Fact]
    public async Task Get_AnonymousResponse_NoNames()
    {
        UseAnonymity(Optional);
        UsePlace(Row(31, createdBy: 7, entity: "North"), number: 1, total: 1);
        UseAnswers();

        var detail = (await _service.GetAsync(SurveyId, 31)).Value;

        detail.Anonymous.Should().BeTrue();
        detail.Name.Should().BeNull();
        detail.EntityName.Should().BeNull();
        _mis.Verify(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Get_LabelsExternalAnswers()
    {
        _questions.Setup(s => s.GetAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<SurveyQuestionDto>>.Success(
            [
                new SurveyQuestionDto { QuestionId = 20, QuestionTypeName = SurveyExternalOptionsService.CenterDropDown },
                new SurveyQuestionDto { QuestionId = 21, QuestionTypeName = SurveyExternalOptionsService.PujyaSaintDropDown },
                new SurveyQuestionDto { QuestionId = 22, QuestionTypeName = SurveyExternalOptionsService.ZoneDropDown },
                new SurveyQuestionDto { QuestionId = 23, QuestionTypeName = "Drop Down" }
            ]));
        _browse.Setup(r => r.GetEntityNamesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, string> { [40] = "Bochasan" });
        _mis.Setup(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new MisPersonModel { PersonId = 7, FirstName = "Ramesh" }, new MisPersonModel { PersonId = 60, FirstName = "Swami" }]);
        UsePlace(Row(31, createdBy: 7), number: 1, total: 1);
        UseAnswers(
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 1, QuestionId = 20, ResponseId = 40 },
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 2, QuestionId = 21, ResponseId = 60 },
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 3, QuestionId = 22, ResponseId = 41 },
            new SurveyResponseAnswerRecord { SurveyResponseAnswerId = 4, QuestionId = 23, ResponseId = 500 });

        var detail = (await _service.GetAsync(SurveyId, 31)).Value;

        detail.Name.Should().Be("Ramesh");
        detail.ExternalOptions.Keys.Should().BeEquivalentTo([20, 21, 22]);
        detail.ExternalOptions[20].Should().Equal(new SurveyExternalOptionDto { Value = 40, Label = "Bochasan" });
        detail.ExternalOptions[21].Should().Equal(new SurveyExternalOptionDto { Value = 60, Label = "Swami" });
        detail.ExternalOptions[22].Should().Equal(new SurveyExternalOptionDto { Value = 41, Label = "#41" });
        _mis.Verify(m => m.GetPersonProfilesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private void UseAnonymity(int codeId)
    {
        _surveys.Setup(s => s.GetDetailAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<SurveyDto>.Success(new SurveyDto { SurveyId = SurveyId, SurveyAnonymousTypeId = codeId }));
    }

    private void UsePage(int page, int pageSize, int total, params SurveyResponseRow[] rows)
    {
        _browse.Setup(r => r.GetPageAsync(SurveyId, page, pageSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResponsePageRows { Rows = rows, Total = total });
    }

    private void UsePlace(SurveyResponseRow row, int number, int total, int? previous = null, int? next = null)
    {
        _browse.Setup(r => r.GetPlaceAsync(SurveyId, row.SurveyResponseId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyResponsePlace { Row = row, Number = number, Total = total, PreviousId = previous, NextId = next });
    }

    private void UseAnswers(params SurveyResponseAnswerRecord[] answers)
    {
        _responses.Setup(r => r.GetAnswersAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(answers);
    }

    private static SurveyResponseRow Row(int id, int createdBy, int? personId = null, string? entity = null)
    {
        return new SurveyResponseRow
        {
            SurveyResponseId = id,
            CreatedBy = createdBy,
            PersonId = personId,
            EntityName = entity,
            Created = Saved,
            LastUpdated = Saved.AddHours(1)
        };
    }

    private static SurveyResponseListItemDto Item(
        int id, int number, bool anonymous = false, string? name = null, string? subject = null, string? entity = null)
    {
        return new SurveyResponseListItemDto
        {
            SurveyResponseId = id,
            Number = number,
            Anonymous = anonymous,
            Name = name,
            SubjectName = subject,
            EntityName = entity,
            Created = DateTime.SpecifyKind(anonymous ? Saved.Date : Saved, DateTimeKind.Utc),
            LastUpdated = DateTime.SpecifyKind(anonymous ? Saved.Date : Saved.AddHours(1), DateTimeKind.Utc)
        };
    }
}
