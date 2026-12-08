using FluentAssertions;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.Persistence;

/// <summary>Paging through a survey's responses on the real legacy table.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyResponseBrowseRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private static readonly DateTime Saved = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    private sealed record Seed(SurveyResponseBrowseRepository Repository, int Survey, int OtherSurvey);

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        return new Seed(
            fixture.CreateRepository<SurveyResponseBrowseRepository>(),
            await InsertSurveyAsync(subType),
            await InsertSurveyAsync(subType));
    }

    [Fact]
    public async Task GetPage_ListsActiveResponsesInArrivalOrder_WithTotal()
    {
        var seed = await ArrangeAsync();
        var ids = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            ids.Add(await InsertResponseAsync(seed.Survey, createdBy: 100 + i));
            if (i == 1)
            {
                await InsertResponseAsync(seed.Survey, deleted: true);
                await InsertResponseAsync(seed.OtherSurvey);
            }
        }

        var page = await seed.Repository.GetPageAsync(seed.Survey, 2, 2);

        page.Total.Should().Be(5);
        page.Rows.Select(r => r.SurveyResponseId).Should().Equal(ids[2], ids[3]);
        page.Rows[0].CreatedBy.Should().Be(102);
        page.Rows[0].Created.Should().Be(Saved);
        page.Rows[0].LastUpdated.Should().Be(Saved.AddHours(1));
    }

    [Fact]
    public async Task GetPage_NamesEntity_FromEntityId_ElsePersonEntityId()
    {
        var seed = await ArrangeAsync();
        int north = await InsertEntityAsync("North Center");
        int south = await InsertEntityAsync("South Center");
        await InsertResponseAsync(seed.Survey, entityId: north, personEntityId: south);
        await InsertResponseAsync(seed.Survey, personEntityId: south);
        await InsertResponseAsync(seed.Survey);

        var page = await seed.Repository.GetPageAsync(seed.Survey, 1, 10);

        page.Rows.Select(r => r.EntityName).Should().Equal("North Center", "South Center", null);
    }

    [Fact]
    public async Task GetPlace_GivesNumberTotalAndNeighbours()
    {
        var seed = await ArrangeAsync();
        int first = await InsertResponseAsync(seed.Survey);
        int second = await InsertResponseAsync(seed.Survey, personId: 9);
        await InsertResponseAsync(seed.Survey, deleted: true);
        int third = await InsertResponseAsync(seed.Survey);
        await InsertResponseAsync(seed.OtherSurvey);
        int fourth = await InsertResponseAsync(seed.Survey);

        var middle = await seed.Repository.GetPlaceAsync(seed.Survey, second);
        var start = await seed.Repository.GetPlaceAsync(seed.Survey, first);
        var end = await seed.Repository.GetPlaceAsync(seed.Survey, fourth);

        middle!.Number.Should().Be(2);
        middle.Total.Should().Be(4);
        middle.PreviousId.Should().Be(first);
        middle.NextId.Should().Be(third);
        middle.Row.SurveyResponseId.Should().Be(second);
        middle.Row.PersonId.Should().Be(9);
        start!.PreviousId.Should().BeNull();
        start.Number.Should().Be(1);
        end!.NextId.Should().BeNull();
        end.Number.Should().Be(4);
    }

    [Fact]
    public async Task GetPlace_OtherSurveyOrDeleted_IsNull()
    {
        var seed = await ArrangeAsync();
        int other = await InsertResponseAsync(seed.OtherSurvey);
        int deleted = await InsertResponseAsync(seed.Survey, deleted: true);

        (await seed.Repository.GetPlaceAsync(seed.Survey, other)).Should().BeNull();
        (await seed.Repository.GetPlaceAsync(seed.Survey, deleted)).Should().BeNull();
    }

    [Fact]
    public async Task GetEntityNames_ReturnsKnownOnly()
    {
        var seed = await ArrangeAsync();
        int north = await InsertEntityAsync("North Center");

        var names = await seed.Repository.GetEntityNamesAsync([north, north + 1000]);

        names.Should().BeEquivalentTo(new Dictionary<int, string> { [north] = "North Center" });
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 0, 0, 1, 1, 1)");
    }

    private static Task<int> InsertEntityAsync(string name)
    {
        return InsertAsync(
            $"INSERT INTO [dbo].[MisEntity] ([DivisionId], [EntityStructureId], [EntityName], [DivisionGeoLevelId], [IsActive]) VALUES (1, 1, '{name}', 1, 1)");
    }

    private static Task<int> InsertResponseAsync(
        int surveyId, bool deleted = false, int createdBy = 1, int? personId = null, int? entityId = null, int? personEntityId = null)
    {
        static string Sql(int? value) => value?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL";
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponse]
                ([SurveyId], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy], [PersonId], [EntityId], [PersonEntityId])
            VALUES ({surveyId}, {(deleted ? 1 : 0)}, '{Saved:yyyy-MM-ddTHH:mm:ss}', {createdBy}, '{Saved.AddHours(1):yyyy-MM-ddTHH:mm:ss}', {createdBy},
                {Sql(personId)}, {Sql(entityId)}, {Sql(personEntityId)})");
    }
}
