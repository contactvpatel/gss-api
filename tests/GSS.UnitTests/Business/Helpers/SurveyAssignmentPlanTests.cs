using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Core.Entities;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyAssignmentPlanTests
{
    private static readonly DateOnly January = new(2026, 1, 31);
    private static readonly DateOnly February = new(2026, 2, 28);
    private static readonly SurveyPositionHolder Helper = new(8, 901);
    private static readonly SurveyPositionHolder Second = new(9, null);

    [Fact]
    public void Compare_NewAssignment_AddsAllOwnersAndDates()
    {
        var change = Compare([Planned(30, 7, 900, Helper, Second)]).Should().ContainSingle().Subject;

        change.SurveyAssignmentId.Should().BeNull();
        change.NewOwners.Should().Equal(Helper, Second);
        change.NewDates.Should().Equal(January, February);
        change.ExistingDates.Should().Be(0);
    }

    [Fact]
    public void Compare_Existing_AddsOnlyMissing()
    {
        var change = Compare(
            [Planned(30, 7, 900, Helper, Second)],
            [Assignment(1, 30, 7, 900)],
            [Owner(1, Helper), Owner(2, Second)],
            [Occurrence(1, January), Occurrence(2, February)]).Single();

        change.SurveyAssignmentId.Should().Be(1);
        change.NewOwners.Should().Equal(Second);
        change.NewDates.Should().Equal(February);
        change.ExistingDates.Should().Be(1);
    }

    [Theory]
    [InlineData(31, 7, 900)]
    [InlineData(30, 6, 900)]
    [InlineData(30, 7, 999)]
    [InlineData(30, 7, null)]
    public void Compare_DifferentEntityPositionOrPerson_IsNew(int entity, int position, int? person)
    {
        var change = Compare([Planned(30, 7, 900)], [Assignment(1, entity, position, person)]).Single();

        change.SurveyAssignmentId.Should().BeNull();
    }

    [Fact]
    public void Compare_Duplicates_UseLowestId()
    {
        var change = Compare(
            [Planned(30, 7, null)],
            [Assignment(5, 30, 7, null), Assignment(3, 30, 7, null)],
            occurrences: [Occurrence(5, January)]).Single();

        change.SurveyAssignmentId.Should().Be(3);
        change.NewDates.Should().Equal(January, February);
    }

    [Fact]
    public void Compare_AfterApplyingTheChanges_FindsNothingNew()
    {
        SurveyPlannedAssignment[] planned = [Planned(30, 7, 900, Helper), Planned(31, 6, null, Second)];
        var first = Compare(planned);
        SurveyAssignment[] assignments =
        [
            .. first.Select((c, i) => Assignment(i + 1, c.Planned.EntityId, c.Planned.Primary.PositionId, c.Planned.Primary.PersonId))
        ];
        SurveyAssignmentOwner[] owners = [.. first.SelectMany((c, i) => c.NewOwners.Select(o => Owner(i + 1, o)))];
        SurveyOccurrence[] occurrences = [.. first.SelectMany((c, i) => c.NewDates.Select(d => Occurrence(i + 1, d)))];

        var second = Compare(planned, assignments, owners, occurrences);

        second.Should().HaveCount(2);
        second.Should().OnlyContain(c => c.SurveyAssignmentId != null && c.ExistingDates == 2);
        second.SelectMany(c => c.NewOwners).Should().BeEmpty();
        second.SelectMany(c => c.NewDates).Should().BeEmpty();
    }

    [Fact]
    public void Summarize_CountsAndOrdersEntities()
    {
        var changes = Compare(
            [Planned(30, 7, 900, Helper), Planned(30, 6, null, Helper, Second), Planned(32, 5, 902)],
            [Assignment(1, 32, 5, 902)],
            occurrences: [Occurrence(1, January)]);
        Dictionary<int, string> names = new() { [30] = "North", [31] = "East" };

        var summary = SurveyAssignmentPlan.Summarize(
            [January, February], new HashSet<int> { 30, 31, 32 }, names, ignoredRows: 2, changes);

        summary.Should().BeEquivalentTo(
            new SurveyAssignmentSummaryDto
            {
                Dates = [January, February],
                CoveredEntityCount = 3,
                AssignableEntityCount = 2,
                PrimaryPositionCount = 3,
                VacantPositionCount = 1,
                NewAssignmentCount = 2,
                NewOwnerCount = 3,
                NewOccurrenceCount = 5,
                ExistingOccurrenceCount = 1,
                IgnoredCoverageRowCount = 2,
                Entities =
                [
                    new() { EntityId = 31, Name = "East" },
                    new()
                    {
                        EntityId = 30,
                        Name = "North",
                        PrimaryPositionCount = 2,
                        VacantPositionCount = 1,
                        SecondaryOwnerCount = 2,
                        NewOccurrenceCount = 4
                    },
                    new() { EntityId = 32, PrimaryPositionCount = 1, NewOccurrenceCount = 1, ExistingOccurrenceCount = 1 }
                ]
            },
            o => o.WithStrictOrdering());
    }

    private static IReadOnlyList<SurveyAssignmentChange> Compare(
        SurveyPlannedAssignment[] planned,
        SurveyAssignment[]? assignments = null,
        SurveyAssignmentOwner[]? owners = null,
        SurveyOccurrence[]? occurrences = null)
    {
        return SurveyAssignmentPlan.Compare(planned, [January, February], assignments ?? [], owners ?? [], occurrences ?? []);
    }

    private static SurveyPlannedAssignment Planned(int entity, int position, int? person, params SurveyPositionHolder[] secondaries)
    {
        return new SurveyPlannedAssignment(entity, new SurveyPositionHolder(position, person), secondaries);
    }

    private static SurveyAssignment Assignment(int id, int entity, int position, int? person)
    {
        return new SurveyAssignment { SurveyAssignmentId = id, EntityId = entity, PositionId = position, PersonId = person };
    }

    private static SurveyAssignmentOwner Owner(int assignmentId, SurveyPositionHolder holder)
    {
        return new SurveyAssignmentOwner
        {
            SurveyAssignmentId = assignmentId,
            PositionId = holder.PositionId,
            PersonId = holder.PersonId
        };
    }

    private static SurveyOccurrence Occurrence(int assignmentId, DateOnly end)
    {
        return new SurveyOccurrence { SurveyAssignmentId = assignmentId, SurveyEndDate = end.ToDateTime(TimeOnly.MinValue) };
    }
}
