using System.Text;
using System.Text.Json;

namespace GSS.Business.Helpers;

/// <summary>
/// The <c>EventSurveyCompletion</c> body EMS and ERS receive, written as the old MVC app wrote it (Newtonsoft defaults):
/// PascalCase names, nulls included, the completion time in UTC with a trailing Z.
/// </summary>
public static class SurveyCompletionPayload
{
    /// <summary>Builds the JSON body.</summary>
    /// <param name="eventId">The launch's event (EMS event, ERS event survey).</param>
    /// <param name="personId">The launch's person, sent even for an anonymous answer, as before.</param>
    /// <param name="surveyId">The survey.</param>
    /// <param name="surveyResponseId">The saved answers; null for an anonymous answer, as before.</param>
    /// <param name="completionDateUtc">Created on the first save, LastUpdated on later ones.</param>
    /// <param name="completionBy">The respondent's user ID.</param>
    public static string Build(
        int? eventId, int? personId, int surveyId, int? surveyResponseId, DateTime completionDateUtc, int completionBy)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            WriteNullable(writer, "EventId", eventId);
            WriteNullable(writer, "PersonId", personId);
            writer.WriteNumber("SurveyId", surveyId);
            WriteNullable(writer, "SurveyResponseId", surveyResponseId);
            writer.WriteString("CompletionDate", DateTime.SpecifyKind(completionDateUtc, DateTimeKind.Utc));
            writer.WriteNumber("CompletionBy", completionBy);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteNullable(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}
