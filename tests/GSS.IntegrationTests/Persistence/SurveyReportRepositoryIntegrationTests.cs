using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.Persistence;

/// <summary>The schedule, owner and coverage repositories on the real legacy tables.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyReportRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private sealed record Seed(
        SurveyScheduleRepository Schedules,
        SurveyOwnerRepository Owners,
        SurveyEntityRepository Entities,
        int Survey,
        int OtherSurvey);

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        return new Seed(
            fixture.CreateRepository<SurveyScheduleRepository>(),
            fixture.CreateRepository<SurveyOwnerRepository>(),
            fixture.CreateRepository<SurveyEntityRepository>(),
            await InsertSurveyAsync(subType),
            await InsertSurveyAsync(subType));
    }

    [Fact]
    public async Task AddAndUpdate_RoundTripEveryScheduleColumn()
    {
        var seed = await ArrangeAsync();
        SurveySchedule schedule = NewSchedule(seed.Survey);
        await seed.Schedules.AddAsync(schedule);

        (await seed.Schedules.GetByIdAsync(schedule.Id)).Should().BeEquivalentTo(
            schedule, o => o.Excluding(s => s.Created).Excluding(s => s.LastUpdated));

        schedule.GeoLevelId = 3;
        schedule.StartDate = new DateTime(2027, 2, 1);
        schedule.EndDate = new DateTime(2027, 2, 28);
        schedule.SurveyFrequencyTypeId = 53;
        schedule.AllowOnDemandSurveyCreation = false;
        (await seed.Schedules.UpdateAsync(schedule)).Should().BeTrue();

        (await seed.Schedules.GetByIdAsync(schedule.Id)).Should().BeEquivalentTo(
            schedule, o => o.Excluding(s => s.Created).Excluding(s => s.LastUpdated));
    }

    [Fact]
    public async Task AddRangeAsync_RoundTripsOwnersAndNullableEntityColumns()
    {
        var seed = await ArrangeAsync();
        SurveyOwner[] owners =
        [
            new() { SurveyId = seed.Survey, SurveyOwnerTypeId = 49, RoleId = 500 },
            new() { SurveyId = seed.Survey, SurveyOwnerTypeId = 50, RoleId = 501 }
        ];
        SurveyEntity[] rows =
        [
            new() { SurveyId = seed.Survey, GeoLevelId = 3 },
            new() { SurveyId = seed.Survey, GeoLevelId = 2, EntityTypeId = 40, EntityId = 20 }
        ];

        await seed.Owners.AddRangeAsync(owners);
        await seed.Entities.AddRangeAsync(rows);

        (await seed.Owners.GetBySurveyAsync(seed.Survey)).Should().BeEquivalentTo(
            owners, o => o.WithStrictOrdering().Excluding(x => x.Created).Excluding(x => x.LastUpdated));
        (await seed.Entities.GetBySurveyAsync(seed.Survey)).Should().BeEquivalentTo(
            rows, o => o.WithStrictOrdering().Excluding(x => x.Created).Excluding(x => x.LastUpdated));
    }

    [Fact]
    public async Task GetBySurveyAsync_SkipsDeletedAndOtherSurveys_OrderedById()
    {
        var seed = await ArrangeAsync();
        SurveySchedule[] schedules = [NewSchedule(seed.Survey), NewSchedule(seed.Survey), NewSchedule(seed.Survey), NewSchedule(seed.OtherSurvey)];
        SurveyOwner[] owners =
        [
            NewOwner(seed.Survey), NewOwner(seed.Survey), NewOwner(seed.Survey), NewOwner(seed.OtherSurvey)
        ];
        SurveyEntity[] rows =
        [
            NewEntity(seed.Survey), NewEntity(seed.Survey), NewEntity(seed.Survey), NewEntity(seed.OtherSurvey)
        ];
        foreach (var schedule in schedules)
        {
            await seed.Schedules.AddAsync(schedule);
        }

        await seed.Owners.AddRangeAsync(owners);
        await seed.Entities.AddRangeAsync(rows);
        await seed.Schedules.DeleteAsync(schedules[1]);
        await seed.Owners.DeleteAsync(owners[1]);
        await seed.Entities.DeleteAsync(rows[1]);

        (await seed.Schedules.GetBySurveyAsync(seed.Survey)).Select(x => x.Id).Should().Equal(schedules[0].Id, schedules[2].Id);
        (await seed.Owners.GetBySurveyAsync(seed.Survey)).Select(x => x.Id).Should().Equal(owners[0].Id, owners[2].Id);
        (await seed.Entities.GetBySurveyAsync(seed.Survey)).Select(x => x.Id).Should().Equal(rows[0].Id, rows[2].Id);
    }

    [Fact]
    public async Task BelongsToSurveyAsync_CountsDeleted_NotOtherSurveys()
    {
        var seed = await ArrangeAsync();
        SurveyEntity row = NewEntity(seed.Survey);
        await seed.Entities.AddAsync(row);
        await seed.Entities.DeleteAsync(row);

        (await seed.Entities.BelongsToSurveyAsync(row.Id, seed.Survey)).Should().BeTrue();
        (await seed.Entities.BelongsToSurveyAsync(row.Id, seed.OtherSurvey)).Should().BeFalse();
        (await seed.Entities.BelongsToSurveyAsync(999999, seed.Survey)).Should().BeFalse();
    }

    private static SurveySchedule NewSchedule(int surveyId)
    {
        return new SurveySchedule
        {
            SurveyId = surveyId,
            GeoLevelId = 2,
            StartDate = new DateTime(2026, 1, 31),
            EndDate = new DateTime(2030, 12, 31),
            SurveyFrequencyTypeId = 51,
            AllowOnDemandSurveyCreation = true
        };
    }

    private static SurveyOwner NewOwner(int surveyId)
    {
        return new SurveyOwner { SurveyId = surveyId, SurveyOwnerTypeId = 50, RoleId = 500 };
    }

    private static SurveyEntity NewEntity(int surveyId)
    {
        return new SurveyEntity { SurveyId = surveyId, GeoLevelId = 3 };
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 0, 0, 1, 1, 1)");
    }
}
