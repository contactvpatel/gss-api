using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>A survey's added-up answers become one card per question, by the question's kind.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyResultsMapperTests
{
    private const int Survey = 9;

    [Theory]
    [InlineData("Drop Down", SurveyResultKinds.Choice)]
    [InlineData("Multiple Radio Button", SurveyResultKinds.Choice)]
    [InlineData("Rating Options", SurveyResultKinds.Scale)]
    [InlineData("Rating Slider", SurveyResultKinds.Scale)]
    [InlineData("Multiple CheckBox", SurveyResultKinds.MultiChoice)]
    [InlineData("Single Checkbox", SurveyResultKinds.Switch)]
    [InlineData("Rating Star", SurveyResultKinds.Stars)]
    [InlineData("Ranking", SurveyResultKinds.Ranking)]
    [InlineData("Number", SurveyResultKinds.Number)]
    [InlineData("Decimal", SurveyResultKinds.Number)]
    [InlineData("Currency", SurveyResultKinds.Number)]
    [InlineData("Text Box", SurveyResultKinds.Text)]
    [InlineData("Text Area (Multiline Text Box)", SurveyResultKinds.Text)]
    [InlineData("Email", SurveyResultKinds.Text)]
    [InlineData("Phone", SurveyResultKinds.Text)]
    [InlineData("Date", SurveyResultKinds.Text)]
    [InlineData("Time", SurveyResultKinds.Text)]
    [InlineData("Date Time", SurveyResultKinds.Text)]
    [InlineData("Consent", SurveyResultKinds.Consent)]
    [InlineData("Signature", SurveyResultKinds.Signature)]
    [InlineData("Region Drop Down", SurveyResultKinds.External)]
    [InlineData("Center Drop Down", SurveyResultKinds.External)]
    [InlineData("Zone Drop Down", SurveyResultKinds.External)]
    [InlineData("KathaSevak Drop Down", SurveyResultKinds.External)]
    [InlineData("Pujya Saint Name Drop Down", SurveyResultKinds.External)]
    [InlineData("Something New", SurveyResultKinds.Other)]
    public void Kinds_For(string questionTypeName, string kind)
    {
        SurveyResultKinds.For(questionTypeName).Should().Be(kind);
    }

    [Fact]
    public void Query_ListsEachKindsQuestions()
    {
        SurveyQuestionDto[] questions =
        [
            Question(1, "Single Checkbox"), Question(2, "Rating Star"), Question(3, "Multiple CheckBox"), Question(4, "Ranking"),
            Question(5, "Currency"), Question(6, "Text Box"), Question(7, "Drop Down"), Question(8, "Signature")
        ];

        var query = SurveyResultKinds.Query(Survey, questions);

        query.SurveyId.Should().Be(Survey);
        query.ValueCountQuestionIds.Should().Equal(1, 2);
        query.ListQuestionIds.Should().Equal(3);
        query.RankingQuestionIds.Should().Equal(4);
        query.NumberQuestionIds.Should().Equal(5);
        query.LatestQuestionIds.Should().Equal(5, 6);
    }

    [Fact]
    public void Choice_ListsOfferedOptionsInOrder_ThenRemovedOnes()
    {
        var question = Question(1, "Drop Down", options: [Option(11, "B", 2), Option(10, "A", 1)]);
        var aggregate = Aggregate(
            answered: [new QuestionCountRow { QuestionId = 1, Count = 4 }],
            responses:
            [
                new OptionCountRow { QuestionId = 1, ResponseId = 10, Count = 2, ResponseName = "A" },
                new OptionCountRow { QuestionId = 1, ResponseId = 30, Count = 1 },
                new OptionCountRow { QuestionId = 1, ResponseId = 20, Count = 1, ResponseName = "X" },
                new OptionCountRow { QuestionId = 2, ResponseId = 10, Count = 7 }
            ]);

        var result = Map([question], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.Choice);
        result.AnsweredCount.Should().Be(4);
        result.Options.Should().Equal(
            new SurveyResultOptionDto { ResponseId = 10, Name = "A", Count = 2, Offered = true },
            new SurveyResultOptionDto { ResponseId = 11, Name = "B", Count = 0, Offered = true },
            new SurveyResultOptionDto { ResponseId = 20, Name = "X", Count = 1, Offered = false },
            new SurveyResultOptionDto { ResponseId = 30, Name = "#30", Count = 1, Offered = false });
    }

    [Fact]
    public void Switch_CountsTrueAsChecked_AndCheckedResponseIds()
    {
        var question = Question(1, "Single Checkbox", options: [Option(50, "Checked", 1), Option(51, "Unchecked", 2)]);
        var aggregate = Aggregate(
            answered: [new QuestionCountRow { QuestionId = 1, Count = 4 }],
            responses: [new OptionCountRow { QuestionId = 1, ResponseId = 50, Count = 1 }],
            values:
            [
                new ValueCountRow { QuestionId = 1, Value = "true", Count = 2 },
                new ValueCountRow { QuestionId = 1, Value = "false", Count = 1 }
            ]);

        var result = Map([question], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.Switch);
        result.Options.Should().Equal(
            new SurveyResultOptionDto { ResponseId = 50, Name = "Checked", Count = 3, Offered = true },
            new SurveyResultOptionDto { ResponseId = 51, Name = "Unchecked", Count = 1, Offered = true });
    }

    [Fact]
    public void Stars_AveragesNonZero_DistributionToRatingCount()
    {
        var question = Question(1, "Rating Star", settings: new QuestionSettingsDto { RatingCount = 4 });
        var aggregate = Aggregate(
            answered: [new QuestionCountRow { QuestionId = 1, Count = 5 }],
            values:
            [
                new ValueCountRow { QuestionId = 1, Value = "0", Count = 3 },
                new ValueCountRow { QuestionId = 1, Value = "2", Count = 1 },
                new ValueCountRow { QuestionId = 1, Value = "4", Count = 1 },
                new ValueCountRow { QuestionId = 1, Value = "9", Count = 1 }
            ]);

        var result = Map([question], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.Stars);
        result.AnsweredCount.Should().Be(2);
        result.Stars!.Average.Should().Be(3m);
        result.Stars.Distribution.Should().Equal(0, 1, 0, 1);
    }

    [Fact]
    public void Stars_WithoutSetting_HasFiveSlots_AndNoAverageWithoutAnswers()
    {
        var result = Map([Question(1, "Rating Star")], Aggregate()).Questions.Single();

        result.AnsweredCount.Should().Be(0);
        result.Stars!.Average.Should().Be(0m);
        result.Stars.Distribution.Should().Equal(0, 0, 0, 0, 0);
    }

    [Fact]
    public void Stars_WithOptions_HasOneSlotPerOption()
    {
        var question = Question(
            1, "Rating Star", options: [Option(1, "Bad", 1), Option(2, "Fine", 2), Option(3, "Good", 3)],
            settings: new QuestionSettingsDto { RatingCount = 7 });
        var aggregate = Aggregate(values:
        [
            new ValueCountRow { QuestionId = 1, Value = "3", Count = 2 },
            new ValueCountRow { QuestionId = 1, Value = "5", Count = 1 }
        ]);

        var result = Map([question], aggregate).Questions.Single();

        result.Stars!.Distribution.Should().Equal(0, 0, 2);
        result.AnsweredCount.Should().Be(2);
    }

    [Fact]
    public void Slider_WithoutOptions_CountsPositions()
    {
        var aggregate = Aggregate(
            responses: [new OptionCountRow { QuestionId = 1, ResponseId = 40, Count = 1, ResponseName = "Old" }],
            values:
            [
                new ValueCountRow { QuestionId = 1, Value = "1", Count = 2 },
                new ValueCountRow { QuestionId = 1, Value = "5", Count = 1 },
                new ValueCountRow { QuestionId = 1, Value = "6", Count = 4 }
            ]);

        var result = Map([Question(1, "Rating Slider")], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.Scale);
        result.Options.Should().Equal(
            new SurveyResultOptionDto { ResponseId = 0, Name = "1", Count = 2, Offered = true },
            new SurveyResultOptionDto { ResponseId = 0, Name = "2", Count = 0, Offered = true },
            new SurveyResultOptionDto { ResponseId = 0, Name = "3", Count = 0, Offered = true },
            new SurveyResultOptionDto { ResponseId = 0, Name = "4", Count = 0, Offered = true },
            new SurveyResultOptionDto { ResponseId = 0, Name = "5", Count = 1, Offered = true },
            new SurveyResultOptionDto { ResponseId = 40, Name = "Old", Count = 1, Offered = false });
    }

    [Fact]
    public void Query_CountsScaleValues()
    {
        var query = SurveyResultKinds.Query(Survey, [Question(1, "Rating Slider"), Question(2, "Rating Options")]);

        query.ValueCountQuestionIds.Should().Equal(1, 2);
    }

    [Fact]
    public void Ranking_BestFirst()
    {
        var question = Question(1, "Ranking", options: [Option(7, "Seven", 1), Option(8, "Eight", 2)]);
        var aggregate = Aggregate(positions:
        [
            new PositionRow { QuestionId = 1, ResponseId = 7, AveragePosition = 2.0m, Count = 2 },
            new PositionRow { QuestionId = 1, ResponseId = 8, AveragePosition = 1.333333m, Count = 2 },
            new PositionRow { QuestionId = 1, ResponseId = 9, AveragePosition = 3m, Count = 1, ResponseName = "Gone" }
        ]);

        var result = Map([question], aggregate).Questions.Single();

        result.Ranking.Should().Equal(
            new SurveyResultRankDto { ResponseId = 8, Name = "Eight", AveragePosition = 1.33m },
            new SurveyResultRankDto { ResponseId = 7, Name = "Seven", AveragePosition = 2.00m },
            new SurveyResultRankDto { ResponseId = 9, Name = "Gone", AveragePosition = 3m });
    }

    [Fact]
    public void Number_CarriesStatsAndSettings()
    {
        var currency = Question(1, "Currency", settings: new QuestionSettingsDto { CurrencyCode = "INR", DecimalPlaces = 3 });
        var number = Question(2, "Number");
        var decimalQuestion = Question(3, "Decimal");
        var aggregate = Aggregate(
            numbers: [new NumberStatsRow { QuestionId = 1, Count = 2, Average = 15.25m, Min = 10m, Max = 20.5m }],
            latest: [new LatestValueRow { QuestionId = 1, Value = "20.5" }]);

        var results = Map([currency, number, decimalQuestion], aggregate).Questions;

        results[0].Kind.Should().Be(SurveyResultKinds.Number);
        results[0].Numbers.Should().Be(new SurveyResultNumbersDto { Average = 15.25m, Min = 10m, Max = 20.5m });
        results[0].CurrencyCode.Should().Be("INR");
        results[0].DecimalPlaces.Should().Be(3);
        results[0].Latest.Should().Equal("20.5");
        results[1].Numbers.Should().BeNull();
        results[1].CurrencyCode.Should().BeNull();
        results[1].DecimalPlaces.Should().Be(0);
        results[2].DecimalPlaces.Should().Be(2);
    }

    [Fact]
    public void Text_LatestCutTo200()
    {
        var aggregate = Aggregate(latest:
        [
            new LatestValueRow { QuestionId = 1, Value = new string('a', 201) },
            new LatestValueRow { QuestionId = 1, Value = new string('b', 200) }
        ]);

        var result = Map([Question(1, "Text Box")], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.Text);
        result.Latest.Should().Equal(new string('a', 200) + "…", new string('b', 200));
    }

    [Fact]
    public void External_Top10WithOther()
    {
        var question = Question(1, "Center Drop Down");
        var rows = Enumerable.Range(1, 12)
            .Select(i => new OptionCountRow { QuestionId = 1, ResponseId = 100 + i, Count = i == 12 ? 1 : 20 - i, EntityName = i == 2 ? null : $"Center {i}" })
            .ToArray();
        var aggregate = Aggregate(responses: rows);

        var result = Map([question], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.External);
        result.Options.Should().HaveCount(10);
        result.Options[0].Should().Be(new SurveyResultOptionDto { ResponseId = 101, Name = "Center 1", Count = 19, Offered = true });
        result.Options[1].Name.Should().Be("#102");
        result.Options.Select(o => o.ResponseId).Should().Equal(101, 102, 103, 104, 105, 106, 107, 108, 109, 110);
        result.OtherCount.Should().Be(9 + 1);
    }

    [Fact]
    public void External_PersonDropDowns_AreNamedById()
    {
        var aggregate = Aggregate(responses: [new OptionCountRow { QuestionId = 1, ResponseId = 77, Count = 1, EntityName = "Some Entity" }]);

        var result = Map([Question(1, "KathaSevak Drop Down")], aggregate).Questions.Single();

        result.Options.Single().Name.Should().Be("#77");
    }

    [Fact]
    public void MultiChoice_AnsweredCountFromAnswered()
    {
        var question = Question(1, "Multiple CheckBox", options: [Option(1, "One", 1), Option(2, "Two", 2)]);
        var aggregate = Aggregate(
            answered: [new QuestionCountRow { QuestionId = 1, Count = 2 }],
            listItems:
            [
                new OptionCountRow { QuestionId = 1, ResponseId = 1, Count = 2 },
                new OptionCountRow { QuestionId = 1, ResponseId = 2, Count = 1 }
            ]);

        var result = Map([question], aggregate).Questions.Single();

        result.Kind.Should().Be(SurveyResultKinds.MultiChoice);
        result.AnsweredCount.Should().Be(2);
        result.Options.Select(o => (o.Name, o.Count)).Should().Equal(("One", 2), ("Two", 1));
    }

    [Fact]
    public void Signature_NeverCarriesValues()
    {
        var aggregate = Aggregate(
            answered: [new QuestionCountRow { QuestionId = 1, Count = 2 }],
            latest: [new LatestValueRow { QuestionId = 1, Value = "data:image/png;base64,AAAA" }]);

        var result = Map([Question(1, "Signature")], aggregate).Questions.Single();

        result.AnsweredCount.Should().Be(2);
        result.Latest.Should().BeEmpty();
        result.Options.Should().BeEmpty();
    }

    [Fact]
    public void QuestionsKeepSurveyOrder_WithSectionNames()
    {
        SurveyQuestionDto[] questions =
        [
            Question(3, "Text Box") with { SectionId = 2, SurveyTemplateId = 30 },
            Question(1, "Consent") with { SectionId = null, SurveyTemplateId = 10 },
            Question(2, "Something New") with { SectionId = 5, SurveyTemplateId = 20 }
        ];
        var aggregate = Aggregate(answered: [new QuestionCountRow { QuestionId = 1, Count = 3 }]);
        aggregate.ResponseCount = 4;
        aggregate.LastResponseAt = new DateTime(2026, 12, 7, 10, 39, 0, DateTimeKind.Unspecified);

        var summary = SurveyResultsMapper.Map(Survey, questions, new Dictionary<int, string> { [2] = "Daily" }, aggregate);

        summary.SurveyId.Should().Be(Survey);
        summary.ResponseCount.Should().Be(4);
        summary.LastResponseAt.Should().Be(new DateTime(2026, 12, 7, 10, 39, 0, DateTimeKind.Utc));
        summary.LastResponseAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        summary.Questions.Select(q => (q.QuestionId, q.SurveyTemplateId, q.SectionName)).Should().Equal(
            (3, 30, "Daily"), (1, 10, null), (2, 20, null));
        summary.Questions[1].Kind.Should().Be(SurveyResultKinds.Consent);
        summary.Questions[1].AnsweredCount.Should().Be(3);
        summary.Questions[2].Kind.Should().Be(SurveyResultKinds.Other);
    }

    private static SurveyResultsSummaryDto Map(IReadOnlyList<SurveyQuestionDto> questions, SurveyResultsAggregate aggregate)
    {
        return SurveyResultsMapper.Map(Survey, questions, new Dictionary<int, string>(), aggregate);
    }

    private static SurveyQuestionDto Question(
        int questionId, string type, IReadOnlyList<SurveyResponseOptionDto>? options = null, QuestionSettingsDto? settings = null)
    {
        return new SurveyQuestionDto
        {
            SurveyTemplateId = questionId * 10,
            QuestionId = questionId,
            Name = $"Question {questionId}",
            QuestionTypeName = type,
            Settings = settings,
            Responses = options ?? []
        };
    }

    private static SurveyResponseOptionDto Option(int responseId, string name, int displayOrder)
    {
        return new SurveyResponseOptionDto { ResponseId = responseId, Name = name, DisplayOrder = displayOrder };
    }

    private static SurveyResultsAggregate Aggregate(
        QuestionCountRow[]? answered = null,
        OptionCountRow[]? responses = null,
        ValueCountRow[]? values = null,
        OptionCountRow[]? listItems = null,
        PositionRow[]? positions = null,
        NumberStatsRow[]? numbers = null,
        LatestValueRow[]? latest = null)
    {
        return new SurveyResultsAggregate
        {
            Answered = answered ?? [],
            Responses = responses ?? [],
            Values = values ?? [],
            ListItems = listItems ?? [],
            Positions = positions ?? [],
            Numbers = numbers ?? [],
            Latest = latest ?? []
        };
    }
}
