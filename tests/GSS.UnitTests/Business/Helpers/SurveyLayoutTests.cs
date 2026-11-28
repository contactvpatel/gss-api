using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyLayoutTests
{
    [Fact]
    public void ToRows_NoLayoutRow_IsOnePerRow_InOrderThenId()
    {
        Ids(SurveyLayout.ToRows([T(3, 2), T(2, 1), T(1, 2)]))
            .Should().BeEquivalentTo(new int[][] { [2], [1], [3] }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void ToRows_ConsecutiveSameRowAndSection_SharesARow()
    {
        Ids(SurveyLayout.ToRows([T(1, 1, 1), T(2, 2, 1), T(3, 3)]))
            .Should().BeEquivalentTo(new int[][] { [1, 2], [3] }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void ToRows_PairSplitByAReorder_IsTwoRows()
    {
        Ids(SurveyLayout.ToRows([T(1, 1, 1), T(3, 2), T(2, 3, 1)])).Should().HaveCount(3);
    }

    [Fact]
    public void ToRows_SameRowOtherSection_IsTwoRows()
    {
        Ids(SurveyLayout.ToRows([T(1, 1, 1, section: 1), T(2, 2, 1, section: 2)])).Should().HaveCount(2);
    }

    [Fact]
    public void ToRows_ThreeSharingARow_IsOneRow()
    {
        Ids(SurveyLayout.ToRows([T(1, 1, 1), T(2, 2, 1), T(3, 3, 1)]))
            .Should().BeEquivalentTo(new int[][] { [1, 2, 3] }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void ToRows_FourSharingARow_NeverExceedsThree()
    {
        Ids(SurveyLayout.ToRows([T(1, 1, 1), T(2, 2, 1), T(3, 3, 1), T(4, 4, 1)]))
            .Should().BeEquivalentTo(new int[][] { [1, 2, 3], [4] }, o => o.WithStrictOrdering());
    }

    [Theory]
    [InlineData(new[] { 1 })]
    [InlineData(new[] { 1, 2, 9 })]
    [InlineData(new[] { 1, 1, 2 })]
    public void Check_IdsNotExactlyTheSurveys_IsAConflict(int[] ids)
    {
        var violation = SurveyLayout.Check(
            Layout([.. ids.Select(i => ((int?)1, new[] { i }))]), [T(1, 1), T(2, 2)], new HashSet<int> { 1 });

        violation.Should().NotBeNull();
        violation!.IsConflict.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(null)]
    public void Check_SectionRowsNotContiguous_IsInvalid(int? section)
    {
        var violation = SurveyLayout.Check(
            Layout((section, [1]), (2, [2]), (section, [3])), [T(1, 1), T(2, 2), T(3, 3)], new HashSet<int> { 1, 2 });

        violation.Should().NotBeNull();
        violation!.IsConflict.Should().BeFalse();
    }

    [Fact]
    public void Check_SectionOutsideTheDepartment_IsInvalid_UnlessTheQuestionsAlreadyHaveIt()
    {
        SurveyLayout.Check(Layout((9, [1])), [T(1, 1, section: 1)], new HashSet<int> { 1 }).Should().NotBeNull();
        SurveyLayout.Check(Layout((9, [1])), [T(1, 1, section: 9)], new HashSet<int> { 1 }).Should().BeNull();
        SurveyLayout.Check(Layout((9, [1, 2])), [T(1, 1, section: 9), T(2, 2, section: 1)], new HashSet<int> { 1 })
            .Should().NotBeNull("only one of the two questions already has the outside section");
    }

    [Fact]
    public void Check_AStoredSplitSection_CanBeSavedBack_OrJoined()
    {
        // The legacy app orders questions without regard to sections.
        SurveyTemplate[] current = [T(1, 1, section: 1), T(2, 2, section: 2), T(3, 3, section: 1)];
        HashSet<int> sections = [1, 2];

        SurveyLayout.Check(Layout((1, [1]), (2, [2]), (1, [3])), current, sections).Should().BeNull();
        SurveyLayout.Check(Layout((1, [3]), (2, [2]), (1, [1])), current, sections).Should().BeNull();
        SurveyLayout.Check(Layout((1, [1]), (1, [3]), (2, [2])), current, sections).Should().BeNull();
    }

    [Fact]
    public void Check_SplittingASectionFurtherThanStored_IsInvalid()
    {
        SurveyTemplate[] current =
            [T(1, 1, section: 1), T(2, 2, section: 1), T(3, 3, section: 2), T(4, 4, section: 1), T(5, 5, section: 3)];

        var violation = SurveyLayout.Check(
            Layout((1, [1]), (2, [3]), (1, [2]), (3, [5]), (1, [4])), current, new HashSet<int> { 1, 2, 3 });

        violation.Should().NotBeNull();
        violation!.IsConflict.Should().BeFalse();
    }

    [Fact]
    public void Check_NoSection_IsAllowed()
    {
        SurveyLayout.Check(Layout((null, [1])), [T(1, 1, section: 1)], new HashSet<int> { 1 }).Should().BeNull();
    }

    [Fact]
    public void Apply_NumbersOrderAcrossTheSurvey_AndMarksOnlySharedRows()
    {
        SurveyTemplate[] current = [T(1, 1), T(2, 2), T(3, 3), T(4, 4), T(5, 5), T(6, 6)];

        SurveyLayout.Apply(Layout((1, [3]), (2, [2, 1]), (2, [4, 5, 6])), current);

        current.Select(t => (t.SurveyTemplateId, t.QuestionOrder, t.LayoutRow, t.SectionId))
            .Should().Equal(new (int, int, int?, int?)[]
            {
                (1, 3, 2, 2), (2, 2, 2, 2), (3, 1, null, 1), (4, 4, 3, 2), (5, 5, 3, 2), (6, 6, 3, 2)
            });
    }

    [Fact]
    public void Apply_ThenToRows_ReadsTheSameRows()
    {
        SurveyTemplate[] current = [T(1, 1), T(2, 2), T(3, 3), T(4, 4), T(5, 5), T(6, 6)];

        SurveyLayout.Apply(Layout((1, [1, 2, 3]), (1, [4]), (1, [5, 6])), current);

        Ids(SurveyLayout.ToRows(current))
            .Should().BeEquivalentTo(new int[][] { [1, 2, 3], [4], [5, 6] }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Apply_ReturnsOnlyChangedTemplates()
    {
        SurveyLayout.Apply(Layout((1, [1]), (1, [2])), [T(1, 1), T(2, 2)]).Should().BeEmpty();
        SurveyLayout.Apply(Layout((1, [1]), (2, [2])), [T(1, 1), T(2, 2)])
            .Select(t => t.SurveyTemplateId).Should().Equal(2);
    }

    private static SurveyTemplate T(int id, int order, int? row = null, int? section = 1)
    {
        return new SurveyTemplate { SurveyTemplateId = id, QuestionOrder = order, LayoutRow = row, SectionId = section };
    }

    private static int[][] Ids(IReadOnlyList<IReadOnlyList<SurveyTemplate>> rows)
    {
        return [.. rows.Select(r => r.Select(t => t.SurveyTemplateId).ToArray())];
    }

    private static SurveyLayoutDto Layout(params (int? Section, int[] Ids)[] rows)
    {
        return new SurveyLayoutDto
        {
            Rows = [.. rows.Select(r => new SurveyLayoutRowDto { SectionId = r.Section, SurveyTemplateIds = r.Ids })]
        };
    }
}
