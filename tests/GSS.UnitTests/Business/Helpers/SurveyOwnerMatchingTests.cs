using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyOwnerMatchingTests
{
    private const int Primary = 500;
    private const int Secondary = 501;
    private const int OtherSecondary = 502;

    [Fact]
    public void Match_PrimaryOnlyInCoveredEntities()
    {
        var planned = Match(
            [30],
            Position(1, Primary, entity: 30, person: 900),
            Position(2, Primary, entity: 31, person: 901),
            Position(3, Primary, entity: null, person: 902),
            Position(4, 999, entity: 30, person: 903));

        planned.Select(p => (p.EntityId, p.Primary)).Should().Equal((30, new SurveyPositionHolder(1, 900)));
    }

    [Fact]
    public void Match_SecondaryByContainedHierarchyName()
    {
        var planned = Match(
            [30],
            Position(1, Primary, 30, 900, "/NA/East/Zone 1"),
            Position(2, Secondary, null, 901, "/NA/East"),
            Position(3, Secondary, null, 902, "/NA/West"),
            Position(4, OtherSecondary, 99, 903, "/Elsewhere", "/NA"));

        planned.Single().Secondaries.Should().Equal(new SurveyPositionHolder(2, 901), new SurveyPositionHolder(4, 903));
    }

    [Fact]
    public void Match_SubstringAlsoMatches_AsLegacy()
    {
        var planned = Match(
            [30],
            Position(1, Primary, 30, 900, "/NA/Zone 10"),
            Position(2, Secondary, null, 901, "/NA/Zone 1"),
            Position(3, Secondary, null, 902, "/na"));

        planned.Single().Secondaries.Should().Equal(new SurveyPositionHolder(2, 901));
    }

    [Fact]
    public void Match_BlankOrMissingNames_NeverMatch_AndVacantIsKept()
    {
        var planned = Match(
            [30, 31],
            Position(1, Primary, 30, person: null, "/NA/East"),
            Position(2, Primary, 31, 900),
            Position(3, Secondary, null, 901),
            Position(4, Secondary, null, 902, "", " "));

        planned.Select(p => p.Primary).Should().Equal(new SurveyPositionHolder(1, null), new SurveyPositionHolder(2, 900));
        planned.SelectMany(p => p.Secondaries).Should().BeEmpty();
    }

    [Fact]
    public void Match_RepeatedPairs_CountOnce()
    {
        var planned = Match(
            [30],
            Position(1, Primary, 30, 900, "/NA/East"),
            Position(1, Primary, 30, 900, "/NA/North"),
            Position(2, Secondary, null, 901, "/NA/East", "/NA"),
            Position(2, Secondary, null, 901, "/NA/North"),
            Position(2, OtherSecondary, null, 901, "/NA"));

        var assignment = planned.Should().ContainSingle().Subject;
        assignment.Secondaries.Should().Equal(new SurveyPositionHolder(2, 901));
    }

    [Fact]
    public void Match_APositionOfBothRoles_FollowsEachRule()
    {
        var planned = Match(
            [30],
            Position(1, Primary, 30, 900, "/NA/East"),
            Position(1, Secondary, 30, 900, "/NA"));

        planned.Single().Primary.Should().Be(new SurveyPositionHolder(1, 900));
        planned.Single().Secondaries.Should().Equal(new SurveyPositionHolder(1, 900));
    }

    private static IReadOnlyList<SurveyPlannedAssignment> Match(int[] entities, params MisOwnerPositionDto[] positions)
    {
        return SurveyOwnerMatching.Match(entities.ToHashSet(), Primary, [Secondary, OtherSecondary], positions);
    }

    private static MisOwnerPositionDto Position(int id, int role, int? entity, int? person, params string[] names)
    {
        return new MisOwnerPositionDto
        {
            PositionId = id,
            RoleId = role,
            EntityId = entity,
            PersonId = person,
            HierarchyNames = names
        };
    }
}
