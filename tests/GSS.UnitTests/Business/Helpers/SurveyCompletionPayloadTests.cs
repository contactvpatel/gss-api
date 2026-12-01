using FluentAssertions;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>
/// The completion body EMS and ERS receive keeps the old app's shape.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyCompletionPayloadTests
{
    [Fact]
    public void Body_HasTheOldNamesOrderAndNulls()
    {
        string json = SurveyCompletionPayload.Build(5531, null, 12, 901, new DateTime(2026, 11, 30, 10, 15, 30, 123, DateTimeKind.Utc), 104233);

        json.Should().Be(
            """{"EventId":5531,"PersonId":null,"SurveyId":12,"SurveyResponseId":901,"CompletionDate":"2026-11-30T10:15:30.123Z","CompletionBy":104233}""");
    }

    [Fact]
    public void CompletionDate_IsUtc_EvenWhenTheValueHasNoKind()
    {
        string json = SurveyCompletionPayload.Build(null, 7, 1, null, new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified), 9);

        json.Should().Contain("\"CompletionDate\":\"2026-01-02T03:04:05Z\"").And.Contain("\"SurveyResponseId\":null");
    }
}
