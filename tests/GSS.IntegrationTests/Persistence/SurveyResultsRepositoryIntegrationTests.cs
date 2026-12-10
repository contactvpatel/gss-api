using FluentAssertions;
using GSS.Core.Models;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.Persistence;

/// <summary>The response summary aggregates on the real legacy answer tables.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyResultsRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private static readonly DateTime Earlier = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Later = new(2026, 12, 2, 10, 30, 0, DateTimeKind.Utc);

    private sealed record Seed(SurveyResultsRepository Repository, int Survey, int OtherSurvey);

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        return new Seed(
            fixture.CreateRepository<SurveyResultsRepository>(),
            await InsertSurveyAsync(subType),
            await InsertSurveyAsync(subType));
    }

    [Fact]
    public async Task CountsResponses_AndLastResponse()
    {
        var seed = await ArrangeAsync();
        await InsertResponseAsync(seed.Survey, Earlier);
        await InsertResponseAsync(seed.Survey, Later);
        await InsertResponseAsync(seed.Survey, Later.AddDays(1), deleted: true);
        await InsertResponseAsync(seed.OtherSurvey, Later.AddDays(2));

        var result = await seed.Repository.GetAsync(Query(seed.Survey));

        result.ResponseCount.Should().Be(2);
        result.LastResponseAt.Should().Be(Later);
    }

    [Fact]
    public async Task NoResponses_CountsZero()
    {
        var seed = await ArrangeAsync();

        var result = await seed.Repository.GetAsync(Query(seed.Survey));

        result.ResponseCount.Should().Be(0);
        result.LastResponseAt.Should().BeNull();
        result.Answered.Should().BeEmpty();
    }

    [Fact]
    public async Task CountsChosenOptions_WithNames()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Agree?", 1);
        int center = await InsertQuestionAsync("Center", 2);
        int yes = await InsertAsync($"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Yes', {Department}, 0, 1, 1)");
        int entity = await InsertAsync(
            "INSERT INTO [dbo].[MisEntity] ([DivisionId], [EntityStructureId], [EntityName], [DivisionGeoLevelId], [IsActive]) VALUES (1, 1, 'North Center', 1, 1)");
        int first = await InsertResponseAsync(seed.Survey, Earlier);
        int second = await InsertResponseAsync(seed.Survey, Later);
        await InsertAnswerAsync(first, question, yes, null);
        await InsertAnswerAsync(second, question, yes, null);
        await InsertAnswerAsync(first, center, entity, null);

        var result = await seed.Repository.GetAsync(Query(seed.Survey));

        result.Responses.Should().BeEquivalentTo(new[]
        {
            new OptionCountRow { QuestionId = question, ResponseId = yes, Count = 2, ResponseName = "Yes" },
            new OptionCountRow { QuestionId = center, ResponseId = entity, Count = 1, EntityName = "North Center" }
        }, o => o.Excluding(r => r.EntityName).Excluding(r => r.ResponseName).WithoutStrictOrdering());
        result.Responses.Single(r => r.QuestionId == question).ResponseName.Should().Be("Yes");
        result.Responses.Single(r => r.QuestionId == center).EntityName.Should().Be("North Center");
        result.Answered.Should().BeEquivalentTo(new[]
        {
            new QuestionCountRow { QuestionId = question, Count = 2 },
            new QuestionCountRow { QuestionId = center, Count = 1 }
        });
    }

    [Fact]
    public async Task CountsListItems_IgnoringMalformedItems()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Pick", 3);
        foreach (string value in new[] { "1,2", "2, 3", "3,,4", "abc", "5," })
        {
            await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, value);
        }

        var result = await seed.Repository.GetAsync(Query(seed.Survey, list: [question]));

        result.ListItems.Where(r => r.QuestionId == question).ToDictionary(r => r.ResponseId, r => r.Count)
            .Should().BeEquivalentTo(new Dictionary<int, int> { [1] = 1, [2] = 2, [3] = 2, [4] = 1, [5] = 1 });
    }

    [Fact]
    public async Task AveragesRankingPositions()
    {
        var seed = await ArrangeAsync();
        int both = await InsertQuestionAsync("Rank both", 4);
        int single = await InsertQuestionAsync("Rank one", 4);
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), both, null, "7,8");
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), both, null, "8,7");
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), single, null, "7,8");
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), single, null, "7,,8");
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), single, null, "x");

        var result = await seed.Repository.GetAsync(Query(seed.Survey, ranking: [both, single]));

        result.Positions.Where(p => p.QuestionId == both).Select(p => (p.ResponseId, p.AveragePosition, p.Count))
            .Should().BeEquivalentTo(new[] { (7, 1.5m, 2), (8, 1.5m, 2) });
        result.Positions.Where(p => p.QuestionId == single).Select(p => (p.ResponseId, p.AveragePosition, p.Count))
            .Should().BeEquivalentTo(new[] { (7, 1m, 1), (8, 2m, 1) });
    }

    [Fact]
    public async Task RankingPositions_SurviveLongValues()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Rank long", 4);
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, "7,8");
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, new string('9', 3999));
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, string.Join(',', Enumerable.Repeat("1", 1000)));

        var result = await seed.Repository.GetAsync(Query(seed.Survey, ranking: [question]));

        result.Positions.Where(p => p.ResponseId is 7 or 8).Select(p => (p.ResponseId, p.AveragePosition, p.Count))
            .Should().BeEquivalentTo(new[] { (7, 1m, 1), (8, 2m, 1) });
    }

    [Fact]
    public async Task SummarisesNumbers_SkippingNonNumbers()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Amount", 5);
        foreach (string value in new[] { "10", "20.5", "12abc", "1,000" })
        {
            await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, value);
        }

        var result = await seed.Repository.GetAsync(Query(seed.Survey, numbers: [question]));

        var stats = result.Numbers.Should().ContainSingle().Subject;
        stats.QuestionId.Should().Be(question);
        stats.Count.Should().Be(2);
        stats.Average.Should().Be(15.25m);
        stats.Min.Should().Be(10m);
        stats.Max.Should().Be(20.5m);
    }

    [Fact]
    public async Task CountsValues_ForSwitchAndStars()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Agree", 6);
        foreach (string value in new[] { "true", "TRUE ", "false" })
        {
            await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, value);
        }

        var result = await seed.Repository.GetAsync(Query(seed.Survey, values: [question]));

        result.Values.Where(v => v.QuestionId == question).ToDictionary(v => v.Value, v => v.Count)
            .Should().BeEquivalentTo(new Dictionary<string, int> { ["true"] = 2, ["false"] = 1 });
    }

    [Fact]
    public async Task ListsLatestValues_NewestFirst_AtMostFive_Cut()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Comments", 7);
        for (int i = 0; i < 5; i++)
        {
            await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier.AddHours(i)), question, null, $"value {i}");
        }

        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Later), question, null, new string('x', 5000));

        var result = await seed.Repository.GetAsync(Query(seed.Survey, latest: [question]));

        var latest = result.Latest.Where(l => l.QuestionId == question).Select(l => l.Value).ToList();
        latest.Should().HaveCount(5);
        latest[0].Should().Be(new string('x', 201));
        latest.Skip(1).Should().Equal("value 4", "value 3", "value 2", "value 1");
    }

    [Fact]
    public async Task IgnoresDeletedResponsesAndAnswers()
    {
        var seed = await ArrangeAsync();
        int choice = await InsertQuestionAsync("Pick", 1);
        int list = await InsertQuestionAsync("Many", 3);
        int number = await InsertQuestionAsync("Amount", 5);
        int text = await InsertQuestionAsync("Comments", 7);
        int live = await InsertResponseAsync(seed.Survey, Earlier);
        int gone = await InsertResponseAsync(seed.Survey, Later, deleted: true);
        foreach (int response in new[] { gone })
        {
            await InsertAnswerAsync(response, choice, 1, null);
            await InsertAnswerAsync(response, list, null, "1");
            await InsertAnswerAsync(response, number, null, "5");
            await InsertAnswerAsync(response, text, null, "hidden");
        }

        await InsertAnswerAsync(live, choice, 1, null, deleted: true);
        await InsertAnswerAsync(live, list, null, "1", deleted: true);
        await InsertAnswerAsync(live, number, null, "5", deleted: true);
        await InsertAnswerAsync(live, text, null, "hidden", deleted: true);

        var result = await seed.Repository.GetAsync(Query(seed.Survey, list: [list], numbers: [number], latest: [text]));

        result.ResponseCount.Should().Be(1);
        result.Answered.Should().BeEmpty();
        result.Responses.Should().BeEmpty();
        result.ListItems.Should().BeEmpty();
        result.Numbers.Should().BeEmpty();
        result.Latest.Should().BeEmpty();
    }

    [Fact]
    public async Task AnsweredCountsNonBlank()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Comments", 7);
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, "  ");
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, null);
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, "ok");

        var result = await seed.Repository.GetAsync(Query(seed.Survey, latest: [question]));

        result.Answered.Should().BeEquivalentTo(new[] { new QuestionCountRow { QuestionId = question, Count = 1 } });
        result.Latest.Select(l => l.Value).Should().Equal("ok");
    }

    [Fact]
    public async Task ManyQuestionIds_StillMatch()
    {
        var seed = await ArrangeAsync();
        int question = await InsertQuestionAsync("Comments", 7);
        await InsertAnswerAsync(await InsertResponseAsync(seed.Survey, Earlier), question, null, "ok");
        int[] ids = [.. Enumerable.Range(100_000, 11), question];

        var result = await seed.Repository.GetAsync(Query(seed.Survey, latest: ids));

        result.Latest.Select(l => l.Value).Should().Equal("ok");
    }

    private static SurveyResultsQuery Query(
        int surveyId, int[]? values = null, int[]? list = null, int[]? ranking = null, int[]? numbers = null, int[]? latest = null)
    {
        return new SurveyResultsQuery(surveyId, values ?? [], list ?? [], ranking ?? [], numbers ?? [], latest ?? []);
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 0, 0, 1, 1, 1)");
    }

    private static Task<int> InsertResponseAsync(int surveyId, DateTime lastUpdated, bool deleted = false)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponse] ([SurveyId], [IsDeleted], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES ({surveyId}, {(deleted ? 1 : 0)}, 1, '{lastUpdated:yyyy-MM-ddTHH:mm:ss}', 1)");
    }

    private static Task<int> InsertAnswerAsync(int responseId, int questionId, int? optionId, string? value, bool deleted = false)
    {
        string option = optionId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        string text = value is null ? "NULL" : $"N'{value.Replace("'", "''", StringComparison.Ordinal)}'";
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponseAnswer] ([SurveyResponseId], [QuestionId], [ResponseId], [Value], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ({responseId}, {questionId}, {option}, {text}, {(deleted ? 1 : 0)}, 1, 1)");
    }
}
