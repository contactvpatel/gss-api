using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>How an export writes each answer and each respondent.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyExportValuesTests
{
    private static readonly DateTime Created = new(2026, 12, 7, 9, 15, 0, DateTimeKind.Unspecified);
    private static readonly DateTime Updated = new(2026, 12, 8, 18, 5, 0, DateTimeKind.Unspecified);

    private static readonly SurveyExportNames Names = new(
        Options: new Dictionary<int, string> { [9] = "Retired option" },
        Entities: new Dictionary<int, string> { [500] = "Bochasan" },
        Persons: new Dictionary<int, string> { [7001] = "Atma Swami", [7002] = "Bhakti Swami", [8001] = "Pujya Swami" });

    [Fact]
    public void Headers_AreTheFixedColumns_ThenTheQuestions()
    {
        SurveyExportValues.Headers([Question(1, "Text Box", name: " Comments "), Question(2, "Drop Down", name: "Hall")])
            .Should().Equal("#", "Submitted (UTC)", "Last changed (UTC)", "Name", "For", "Entity", "Comments", "Hall");
    }

    [Theory]
    [InlineData("Drop Down", 1, "Yes")]
    [InlineData("Multiple Radio Button", 2, "No")]
    [InlineData("Rating Options", 1, "Yes")]
    [InlineData("Drop Down", 9, "Retired option")]
    [InlineData("Drop Down", 77, "#77")]
    public void OptionAnswer_IsTheOptionsName(string type, int responseId, string expected)
    {
        Cell(Question(1, type, Option(1, "Yes"), Option(2, "No")), responseId: responseId).Should().Be(ExportCell.FromText(expected));
    }

    [Theory]
    [InlineData("Multiple CheckBox", "2,1", "No; Yes")]
    [InlineData("Ranking", "2,9,1", "No; Retired option; Yes")]
    [InlineData("Multiple CheckBox", "1,,x, 2 ,77", "Yes; x; No; #77")]
    [InlineData("Multiple CheckBox", " , ", null)]
    public void ListAnswer_NamesEachOption_InTheStoredOrder(string type, string value, string? expected)
    {
        Cell(Question(1, type, Option(1, "Yes"), Option(2, "No")), value: value).Should().Be(ExportCell.FromText(expected));
    }

    [Theory]
    [InlineData("true", "Checked")]
    [InlineData("False", "Unchecked")]
    public void SingleCheckbox_IsCheckedOrUnchecked(string value, string expected)
    {
        Cell(Question(1, "Single Checkbox"), value: value).Should().Be(ExportCell.FromText(expected));
    }

    [Fact]
    public void SingleCheckbox_LegacyOptionId_IsTheOptionsName()
    {
        Cell(Question(1, "Single Checkbox", Option(4, "Checked")), responseId: 4).Should().Be(ExportCell.FromText("Checked"));
    }

    [Theory]
    [InlineData("4", 4)]
    [InlineData("0", null)]
    public void Stars_AreANumber_AndZeroIsNoAnswer(string value, int? expected)
    {
        Cell(Question(1, QuestionTypeNames.RatingStar), value: value)
            .Should().Be(expected is { } stars ? ExportCell.FromNumber(stars) : ExportCell.Empty);
    }

    [Fact]
    public void SliderWithoutOptions_IsItsPosition()
    {
        Cell(Question(1, "Rating Slider"), value: "3").Should().Be(ExportCell.FromNumber(3));
    }

    [Theory]
    [InlineData(QuestionTypeNames.Number, "-12", "-12")]
    [InlineData(QuestionTypeNames.Decimal, "1234.50", "1234.50")]
    [InlineData(QuestionTypeNames.Currency, "0.5", "0.5")]
    public void Numbers_AreNumberCells(string type, string value, string expected)
    {
        Cell(Question(1, type), value: value)
            .Should().Be(ExportCell.FromNumber(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData("12abc")]
    [InlineData("1,000")]
    public void NumbersThatDoNotParse_StayText(string value)
    {
        Cell(Question(1, QuestionTypeNames.Number), value: value).Should().Be(ExportCell.FromText(value));
    }

    [Fact]
    public void Text_IsAsStored()
    {
        Cell(Question(1, "Date"), value: "12/07/2026").Should().Be(ExportCell.FromText("12/07/2026"));
    }

    [Fact]
    public void Signature_IsSigned_NeverTheImage()
    {
        Cell(Question(1, QuestionTypeNames.Signature), value: "data:image/png;base64,AAAA").Should().Be(ExportCell.FromText("Signed"));
    }

    [Fact]
    public void Consent_IsAgreed()
    {
        Cell(Question(1, QuestionTypeNames.Consent), value: "Agreed").Should().Be(ExportCell.FromText("Agreed"));
    }

    [Theory]
    [InlineData(SurveyExternalOptionsService.CenterDropDown, 500, "Bochasan")]
    [InlineData(SurveyExternalOptionsService.ZoneDropDown, 501, "#501")]
    [InlineData(SurveyExternalOptionsService.PujyaSaintDropDown, 8001, "Pujya Swami")]
    [InlineData(SurveyExternalOptionsService.KathaSevakDropDown, 8002, "#8002")]
    public void External_IsNamedFromMisEntityOrMis(string type, int id, string expected)
    {
        Cell(Question(1, type), responseId: id).Should().Be(ExportCell.FromText(expected));
    }

    [Fact]
    public void NoAnswer_IsEmpty()
    {
        SurveyExportValues.Answer(Question(1, "Text Box"), null, Names).Should().Be(ExportCell.Empty);
    }

    [Fact]
    public void Lookups_CollectTheIdsToName()
    {
        var questions = new[]
        {
            Question(1, "Drop Down", Option(1, "Yes")),
            Question(2, "Multiple CheckBox", Option(2, "A")),
            Question(3, SurveyExternalOptionsService.CenterDropDown),
            Question(4, SurveyExternalOptionsService.PujyaSaintDropDown),
            Question(5, "Text Box")
        };
        var answers = new[]
        {
            Answer(1, responseId: 1), Answer(1, responseId: 9), Answer(2, value: "2,10,x"), Answer(3, responseId: 500),
            Answer(4, responseId: 8001), Answer(5, value: "12"), Answer(6, responseId: 99)
        };

        var ids = SurveyExportValues.IdsToName(questions, answers);

        ids.OptionIds.Should().BeEquivalentTo([9, 10]);
        ids.EntityIds.Should().BeEquivalentTo([500]);
        ids.PersonIds.Should().BeEquivalentTo([8001]);
    }

    [Fact]
    public void Row_NamesWhoAndForWhom_WithTheEntityAndTimes()
    {
        var cells = Row(new SurveyResponseRow { SurveyResponseId = 40, CreatedBy = 7001, PersonId = 7002, EntityName = "Sarangpur", Created = Created, LastUpdated = Updated },
            SurveyAnonymity.No);

        cells.Should().Equal(
            ExportCell.FromNumber(3),
            ExportCell.FromDateTime(DateTime.SpecifyKind(Created, DateTimeKind.Utc)),
            ExportCell.FromDateTime(DateTime.SpecifyKind(Updated, DateTimeKind.Utc)),
            ExportCell.FromText("Atma Swami"),
            ExportCell.FromText("Bhakti Swami"),
            ExportCell.FromText("Sarangpur"),
            ExportCell.FromText("Comment"));
    }

    [Fact]
    public void Row_ForHimself_LeavesForEmpty_AndAnUnknownNameSaysSo()
    {
        var cells = Row(new SurveyResponseRow { CreatedBy = 7999, PersonId = 7999, Created = Created, LastUpdated = Updated }, SurveyAnonymity.No);

        cells[3].Should().Be(ExportCell.FromText("Name not found"));
        cells[4].Should().Be(ExportCell.Empty);
    }

    [Fact]
    public void Row_WithoutAFiller_HasNoName()
    {
        Row(new SurveyResponseRow { CreatedBy = 0, Created = Created, LastUpdated = Updated }, SurveyAnonymity.No)[3]
            .Should().Be(ExportCell.Empty);
    }

    [Fact]
    public void Row_WithoutAFiller_NamesThePersonItIsAbout()
    {
        var cells = Row(new SurveyResponseRow { CreatedBy = 0, PersonId = 7002, Created = Created, LastUpdated = Updated }, SurveyAnonymity.No);

        cells[3].Should().Be(ExportCell.FromText("Bhakti Swami"));
        cells[4].Should().Be(ExportCell.Empty);
    }

    [Theory]
    [InlineData(SurveyAnonymity.Yes, 7002)]
    [InlineData(SurveyAnonymity.Optional, null)]
    public void Row_Anonymous_NamesNoOne_AndGivesTheDayOnly(string anonymity, int? personId)
    {
        var cells = Row(new SurveyResponseRow { CreatedBy = 7001, PersonId = personId, EntityName = "Sarangpur", Created = Created, LastUpdated = Updated },
            anonymity);

        cells.Take(6).Should().Equal(
            ExportCell.FromNumber(3),
            ExportCell.FromDate(Created),
            ExportCell.FromDate(Updated),
            ExportCell.FromText("Anonymous"),
            ExportCell.Empty,
            ExportCell.Empty);
        cells[6].Should().Be(ExportCell.FromText("Comment"), "answers are still written");
    }

    private static List<ExportCell> Row(SurveyResponseRow row, string anonymity)
    {
        var question = Question(5, "Text Box");
        var answers = new Dictionary<int, SurveyResponseAnswerRecord> { [5] = Answer(5, value: "Comment") };
        return [.. SurveyExportValues.Row(row, 3, anonymity, [question], answers, Names)];
    }

    private static ExportCell Cell(SurveyQuestionDto question, int? responseId = null, string? value = null)
    {
        return SurveyExportValues.Answer(question, Answer(question.QuestionId, responseId, value), Names);
    }

    private static SurveyResponseAnswerRecord Answer(int questionId, int? responseId = null, string? value = null)
    {
        return new SurveyResponseAnswerRecord { QuestionId = questionId, ResponseId = responseId, Value = value };
    }

    private static SurveyResponseOptionDto Option(int id, string name)
    {
        return new SurveyResponseOptionDto { ResponseId = id, Name = name, DisplayOrder = id };
    }

    private static SurveyQuestionDto Question(int id, string type, params SurveyResponseOptionDto[] options)
    {
        return new SurveyQuestionDto { QuestionId = id, Name = "Q" + id, QuestionTypeName = type, Responses = options };
    }

    private static SurveyQuestionDto Question(int id, string type, string name)
    {
        return new SurveyQuestionDto { QuestionId = id, Name = name, QuestionTypeName = type };
    }
}
