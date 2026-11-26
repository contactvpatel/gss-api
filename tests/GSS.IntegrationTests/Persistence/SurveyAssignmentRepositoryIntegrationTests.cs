using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.Persistence;

/// <summary>The assignment, assignment owner and occurrence repositories on the real legacy tables.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyAssignmentRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private static readonly DateTime January = new(2026, 1, 31);

    private sealed record Seed(
        SurveyAssignmentRepository Assignments,
        SurveyAssignmentOwnerRepository Owners,
        SurveyOccurrenceRepository Occurrences,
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
            fixture.CreateRepository<SurveyAssignmentRepository>(),
            fixture.CreateRepository<SurveyAssignmentOwnerRepository>(),
            fixture.CreateRepository<SurveyOccurrenceRepository>(),
            await InsertSurveyAsync(subType),
            await InsertSurveyAsync(subType));
    }

    [Fact]
    public async Task AddRangeAsync_RoundTripsEveryColumn()
    {
        var seed = await ArrangeAsync();
        SurveyAssignment[] assignments = [NewAssignment(seed.Survey, person: 900), NewAssignment(seed.Survey, person: null)];
        await seed.Assignments.AddRangeAsync(assignments);
        SurveyAssignmentOwner[] owners =
        [
            NewOwner(assignments[0].Id, person: 901),
            NewOwner(assignments[1].Id, person: null)
        ];
        SurveyOccurrence[] occurrences =
        [
            NewOccurrence(assignments[0].Id, January),
            new()
            {
                SurveyAssignmentId = assignments[1].Id,
                SurveyEndDate = January,
                SurveyDueDate = new DateTime(2026, 2, 5),
                SurveySubmittedDate = new DateTime(2026, 2, 1, 10, 30, 0)
            }
        ];
        await seed.Owners.AddRangeAsync(owners);
        await seed.Occurrences.AddRangeAsync(occurrences);

        (await seed.Assignments.GetBySurveyAsync(seed.Survey)).Should().BeEquivalentTo(
            assignments, o => o.WithStrictOrdering().Excluding(x => x.Created).Excluding(x => x.LastUpdated));
        (await seed.Owners.GetBySurveyAsync(seed.Survey)).Should().BeEquivalentTo(
            owners, o => o.WithStrictOrdering().Excluding(x => x.Created).Excluding(x => x.LastUpdated));
        (await seed.Occurrences.GetBySurveyAsync(seed.Survey, January, January)).Should().BeEquivalentTo(
            occurrences, o => o.WithStrictOrdering().Excluding(x => x.Created).Excluding(x => x.LastUpdated));
        occurrences[0].SurveyDueDate.Should().Be(new DateTime(2026, 2, 5));
    }

    [Fact]
    public async Task GetBySurveyAsync_SkipsDeletedOtherSurveysAndDeletedAssignments()
    {
        var seed = await ArrangeAsync();
        SurveyAssignment[] assignments =
        [
            NewAssignment(seed.Survey, 900), NewAssignment(seed.Survey, 901), NewAssignment(seed.OtherSurvey, 902)
        ];
        await seed.Assignments.AddRangeAsync(assignments);
        // Per assignment: a row that stays and a row deleted on its own.
        SurveyAssignmentOwner[] owners = [.. assignments.SelectMany(a => new[] { NewOwner(a.Id, 1), NewOwner(a.Id, 2) })];
        SurveyOccurrence[] occurrences =
        [
            .. assignments.SelectMany(a => new[] { NewOccurrence(a.Id, January), NewOccurrence(a.Id, January) })
        ];
        await seed.Owners.AddRangeAsync(owners);
        await seed.Occurrences.AddRangeAsync(occurrences);
        await seed.Owners.DeleteAsync(owners[1]);
        await seed.Occurrences.DeleteAsync(occurrences[1]);
        await seed.Assignments.DeleteAsync(assignments[1]);

        (await seed.Assignments.GetBySurveyAsync(seed.Survey)).Select(x => x.Id).Should().Equal(assignments[0].Id);
        (await seed.Owners.GetBySurveyAsync(seed.Survey)).Select(x => x.Id).Should().Equal(owners[0].Id);
        (await seed.Occurrences.GetBySurveyAsync(seed.Survey, January, January)).Select(x => x.Id)
            .Should().Equal(occurrences[0].Id);
        (await seed.Occurrences.GetEndDatesAsync(seed.Survey)).Should().Equal(January);
    }

    [Fact]
    public async Task Occurrences_GetBySurveyAsync_IncludesBothEnds()
    {
        var seed = await ArrangeAsync();
        SurveyAssignment assignment = NewAssignment(seed.Survey, 900);
        await seed.Assignments.AddAsync(assignment);
        SurveyOccurrence[] occurrences =
        [
            .. new[] { 1, 5, 10, 15, 20 }.Select(day => NewOccurrence(assignment.Id, new DateTime(2026, 3, day)))
        ];
        await seed.Occurrences.AddRangeAsync(occurrences);

        var found = await seed.Occurrences.GetBySurveyAsync(seed.Survey, new DateTime(2026, 3, 5), new DateTime(2026, 3, 15));

        found.Select(o => o.SurveyEndDate.Day).Should().Equal(5, 10, 15);
    }

    [Fact]
    public async Task GetEndDatesAsync_IsDistinctAndAscending()
    {
        var seed = await ArrangeAsync();
        SurveyAssignment[] assignments = [NewAssignment(seed.Survey, 900), NewAssignment(seed.Survey, 901)];
        await seed.Assignments.AddRangeAsync(assignments);
        await seed.Occurrences.AddRangeAsync(
        [
            NewOccurrence(assignments[0].Id, new DateTime(2026, 2, 28)),
            NewOccurrence(assignments[0].Id, January),
            NewOccurrence(assignments[1].Id, January)
        ]);

        (await seed.Occurrences.GetEndDatesAsync(seed.Survey)).Should().Equal(January, new DateTime(2026, 2, 28));
        (await seed.Occurrences.GetEndDatesAsync(seed.OtherSurvey)).Should().BeEmpty();
    }

    private static SurveyAssignment NewAssignment(int surveyId, int? person)
    {
        return new SurveyAssignment
        {
            SurveyId = surveyId,
            GeoLevelId = 3,
            EntityId = 30,
            SurveyOwnerTypeId = 49,
            PositionId = 7,
            PersonId = person
        };
    }

    private static SurveyAssignmentOwner NewOwner(int assignmentId, int? person)
    {
        return new SurveyAssignmentOwner
        {
            SurveyAssignmentId = assignmentId,
            SurveyOwnerTypeId = 50,
            PositionId = 8,
            PersonId = person
        };
    }

    private static SurveyOccurrence NewOccurrence(int assignmentId, DateTime end)
    {
        return new SurveyOccurrence
        {
            SurveyAssignmentId = assignmentId,
            SurveyEndDate = end,
            SurveyDueDate = end.AddDays(5)
        };
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 0, 0, 1, 1, 1)");
    }
}
