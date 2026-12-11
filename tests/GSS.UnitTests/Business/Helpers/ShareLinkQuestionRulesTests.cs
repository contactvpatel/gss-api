using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Core.Entities;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class ShareLinkQuestionRulesTests
{
    private static SurveyQuestionDto Question(string typeName, string name = "Q") =>
        new() { QuestionTypeName = typeName, Name = name };

    [Theory]
    [InlineData("Region Drop Down")]
    [InlineData("Center Drop Down")]
    [InlineData("Zone Drop Down")]
    [InlineData("KathaSevak Drop Down")]
    public void Check_PositionDependentTypes_BlockBothModes(string type)
    {
        ShareLinkQuestionRules.Check([Question(type, "Which one?")], ShareLinkAccessModes.Sso).Should().Equal("Which one?");
        ShareLinkQuestionRules.Check([Question(type, "Which one?")], ShareLinkAccessModes.Public).Should().Equal("Which one?");
    }

    [Fact]
    public void Check_PujyaSaint_BlocksOnlyPublic()
    {
        var questions = new[] { Question("Pujya Saint Name Drop Down", "Saint") };

        ShareLinkQuestionRules.Check(questions, ShareLinkAccessModes.Sso).Should().BeEmpty();
        ShareLinkQuestionRules.Check(questions, ShareLinkAccessModes.Public).Should().Equal("Saint");
    }

    [Fact]
    public void Check_OrdinaryQuestions_AreAllowed_AndNamesKeepSurveyOrder()
    {
        var questions = new[]
        {
            Question("Text", "Name"),
            Question("Zone Drop Down", "Zone"),
            Question("Number", "Age"),
            Question("Region Drop Down", "Region")
        };

        ShareLinkQuestionRules.Check(questions.Where(q => q.QuestionTypeName is "Text" or "Number"), ShareLinkAccessModes.Public)
            .Should().BeEmpty();
        ShareLinkQuestionRules.Check(questions, ShareLinkAccessModes.Public).Should().Equal("Zone", "Region");
    }
}
