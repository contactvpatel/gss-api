using FluentAssertions;
using GSS.Business.Helpers;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyRespondentsTests
{
    [Theory]
    [InlineData(SurveyAnonymity.Yes, 5, true)]
    [InlineData(SurveyAnonymity.Optional, null, true)]
    [InlineData(SurveyAnonymity.Optional, 5, false)]
    [InlineData(SurveyAnonymity.No, null, false)]
    [InlineData(SurveyAnonymity.No, 5, false)]
    public void IsAnonymous_BySurveySettingAndPerson(string anonymity, int? personId, bool expected)
    {
        SurveyRespondents.IsAnonymous(anonymity, personId).Should().Be(expected);
    }

    [Fact]
    public void PersonIdsToName_NamedSurvey_RespondentsAndSubjects_WithoutZero()
    {
        SurveyRespondents.PersonIdsToName(Rows(), SurveyAnonymity.No).Should().BeEquivalentTo([7, 9]);
    }

    [Fact]
    public void PersonIdsToName_AnonymousSurvey_None()
    {
        SurveyRespondents.PersonIdsToName(Rows(), SurveyAnonymity.Yes).Should().BeEmpty();
    }

    [Fact]
    public void PersonIdsToName_OptionalSurvey_OnlyRowsWithAPerson()
    {
        var rows = new[]
        {
            new SurveyResponseRow { CreatedBy = 3, PersonId = null },
            new SurveyResponseRow { CreatedBy = 0, PersonId = 9 },
            new SurveyResponseRow { CreatedBy = 7, PersonId = 7 }
        };

        SurveyRespondents.PersonIdsToName(rows, SurveyAnonymity.Optional).Should().BeEquivalentTo([9, 7]);
    }

    [Theory]
    [InlineData(7, 9, 7, 9)]
    [InlineData(7, 7, 7, null)]
    [InlineData(7, null, 7, null)]
    [InlineData(0, 9, 9, null)]
    [InlineData(0, null, 0, null)]
    public void RespondentAndSubject_WithoutAFiller_ThePersonItIsAboutAnswered(int createdBy, int? personId, int respondent, int? subject)
    {
        var row = new SurveyResponseRow { CreatedBy = createdBy, PersonId = personId };

        SurveyRespondents.RespondentId(row).Should().Be(respondent);
        SurveyRespondents.SubjectId(row).Should().Be(subject);
    }

    [Fact]
    public void FullName_SkipsBlankParts()
    {
        SurveyRespondents.FullName(new MisPersonModel { FirstName = " Ramesh ", MiddleName = " ", LastName = "Patel" })
            .Should().Be("Ramesh Patel");
        SurveyRespondents.FullName(new MisPersonModel { FirstName = " ", LastName = null }).Should().BeNull();
    }

    [Theory]
    [InlineData("Yes", SurveyAnonymity.Yes)]
    [InlineData(" optional ", SurveyAnonymity.Optional)]
    [InlineData("No", SurveyAnonymity.No)]
    [InlineData(null, SurveyAnonymity.No)]
    [InlineData("Something", SurveyAnonymity.No)]
    public void Anonymity_FromCodeName(string? name, string expected)
    {
        SurveyAnonymity.FromCodeName(name).Should().Be(expected);
    }

    private static SurveyResponseRow[] Rows()
    {
        return
        [
            new SurveyResponseRow { CreatedBy = 7, PersonId = null },
            new SurveyResponseRow { CreatedBy = 0, PersonId = 9 },
            new SurveyResponseRow { CreatedBy = 7, PersonId = 7 }
        ];
    }
}
