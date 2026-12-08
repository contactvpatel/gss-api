using System.Globalization;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>Names an export needs: options (<c>dbo.Response</c>), organizations (<c>dbo.MisEntity</c>) and MIS persons.</summary>
/// <param name="Options">Names of options the questions no longer list, by ID.</param>
/// <param name="Entities">Organization names by ID.</param>
/// <param name="Persons">Person names by MIS person ID.</param>
public sealed record SurveyExportNames(
    IReadOnlyDictionary<int, string> Options,
    IReadOnlyDictionary<int, string> Entities,
    IReadOnlyDictionary<int, string> Persons);

/// <summary>The IDs a set of answers needs named: options the questions do not list, organizations and persons.</summary>
public sealed record SurveyExportIds(IReadOnlySet<int> OptionIds, IReadOnlySet<int> EntityIds, IReadOnlySet<int> PersonIds);

/// <summary>
/// The rows of a response export: the fixed columns (number, times, who, for whom, entity), then one per question with
/// its answer as readable text, a number or nothing. Anonymous responses (<see cref="SurveyRespondents"/>) name no one
/// and give the day only. Pure: no I/O.
/// </summary>
public static class SurveyExportValues
{
    /// <summary>The fixed columns before the questions.</summary>
    public static IReadOnlyList<string> FixedHeaders { get; } =
        ["#", "Submitted (UTC)", "Last changed (UTC)", "Name", "For", "Entity"];

    /// <summary>Written for a person MIS has no name for.</summary>
    public const string NameNotFound = "Name not found";

    /// <summary>Written for an anonymous respondent.</summary>
    public const string Anonymous = "Anonymous";

    private const string ListSeparator = "; ";

    private static readonly HashSet<string> EntityDropDowns = new(StringComparer.OrdinalIgnoreCase)
    {
        SurveyExternalOptionsService.RegionDropDown,
        SurveyExternalOptionsService.CenterDropDown,
        SurveyExternalOptionsService.ZoneDropDown
    };

    /// <summary>The header row: the fixed columns, then each question's text.</summary>
    public static IReadOnlyList<string> Headers(IReadOnlyList<SurveyQuestionDto> questions)
    {
        ArgumentNullException.ThrowIfNull(questions);
        return [.. FixedHeaders, .. questions.Select(q => q.Name.Trim())];
    }

    /// <summary>One response's row.</summary>
    /// <param name="row">The response.</param>
    /// <param name="number">Its place in arrival order, from 1.</param>
    /// <param name="anonymity">The survey's anonymity (<see cref="SurveyAnonymity"/>).</param>
    /// <param name="questions">The survey's questions, in survey order.</param>
    /// <param name="answers">The response's answers, the first per question, by question ID.</param>
    /// <param name="names">Names of options, organizations and persons.</param>
    public static IReadOnlyList<ExportCell> Row(
        SurveyResponseRow row,
        int number,
        string anonymity,
        IReadOnlyList<SurveyQuestionDto> questions,
        IReadOnlyDictionary<int, SurveyResponseAnswerRecord> answers,
        SurveyExportNames names)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(answers);
        ArgumentNullException.ThrowIfNull(names);

        bool anonymous = SurveyRespondents.IsAnonymous(anonymity, row.PersonId);
        // Legacy datetime as stored, read as UTC (as the API sends it).
        var created = DateTime.SpecifyKind(row.Created, DateTimeKind.Utc);
        var updated = DateTime.SpecifyKind(row.LastUpdated, DateTimeKind.Utc);
        var cells = new List<ExportCell>(FixedHeaders.Count + questions.Count)
        {
            ExportCell.FromNumber(number),
            anonymous ? ExportCell.FromDate(created) : ExportCell.FromDateTime(created),
            anonymous ? ExportCell.FromDate(updated) : ExportCell.FromDateTime(updated),
            ExportCell.FromText(anonymous ? Anonymous : PersonName(SurveyRespondents.RespondentId(row), names)),
            anonymous || SurveyRespondents.SubjectId(row) is not { } subject
                ? ExportCell.Empty
                : ExportCell.FromText(PersonName(subject, names)),
            anonymous ? ExportCell.Empty : ExportCell.FromText(row.EntityName?.Trim())
        };
        cells.AddRange(questions.Select(q => Answer(q, answers.GetValueOrDefault(q.QuestionId), names)));
        return cells;
    }

    /// <summary>One answer's cell; empty without an answer.</summary>
    public static ExportCell Answer(SurveyQuestionDto question, SurveyResponseAnswerRecord? answer, SurveyExportNames names)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(names);
        if (answer is null)
        {
            return ExportCell.Empty;
        }

        string? value = string.IsNullOrWhiteSpace(answer.Value) ? null : answer.Value;
        string type = question.QuestionTypeName.Trim();
        return SurveyResultKinds.For(type) switch
        {
            SurveyResultKinds.MultiChoice or SurveyResultKinds.Ranking => ExportCell.FromText(ListText(question, value, names)),
            SurveyResultKinds.Switch when answer.ResponseId is null => ExportCell.FromText(SwitchText(value)),
            SurveyResultKinds.Stars => StarsCell(value),
            SurveyResultKinds.Number => NumberCell(value),
            SurveyResultKinds.Consent => ExportCell.FromText(value?.Trim()),
            SurveyResultKinds.Signature => value is null ? ExportCell.Empty : ExportCell.FromText("Signed"),
            SurveyResultKinds.External when answer.ResponseId is { } id => ExportCell.FromText(ExternalName(type, id, names)),
            SurveyResultKinds.Scale when answer.ResponseId is null => IntegerOrText(value),
            _ when answer.ResponseId is { } id => ExportCell.FromText(OptionName(question, id, names)),
            _ => ExportCell.FromText(value)
        };
    }

    /// <summary>The IDs the answers need named: options their questions do not list, organizations, MIS persons.</summary>
    public static SurveyExportIds IdsToName(IReadOnlyList<SurveyQuestionDto> questions, IEnumerable<SurveyResponseAnswerRecord> answers)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(answers);
        var byId = questions.GroupBy(q => q.QuestionId).ToDictionary(g => g.Key, g => g.First());
        HashSet<int> options = [];
        HashSet<int> entities = [];
        HashSet<int> persons = [];
        foreach (var answer in answers)
        {
            if (!byId.TryGetValue(answer.QuestionId, out var question))
            {
                continue;
            }

            string type = question.QuestionTypeName.Trim();
            string kind = SurveyResultKinds.For(type);
            if (kind is SurveyResultKinds.MultiChoice or SurveyResultKinds.Ranking)
            {
                options.UnionWith(ListIds(answer.Value).Where(id => !Lists(question, id)));
            }
            else if (kind == SurveyResultKinds.External && answer.ResponseId is { } external)
            {
                (EntityDropDowns.Contains(type) ? entities : persons).Add(external);
            }
            else if (answer.ResponseId is { } option && !Lists(question, option))
            {
                options.Add(option);
            }
        }

        return new SurveyExportIds(options, entities, persons);
    }

    private static string PersonName(int personId, SurveyExportNames names)
    {
        return personId <= 0 ? string.Empty : names.Persons.GetValueOrDefault(personId) ?? NameNotFound;
    }

    private static string? ListText(SurveyQuestionDto question, string? value, SurveyExportNames names)
    {
        if (value is null)
        {
            return null;
        }

        var items = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(item => int.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                ? OptionName(question, id, names)
                : item)
            .ToList();
        return items.Count == 0 ? null : string.Join(ListSeparator, items);
    }

    private static IEnumerable<int> ListIds(string? value)
    {
        foreach (string item in (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(item, NumberStyles.None, CultureInfo.InvariantCulture, out int id))
            {
                yield return id;
            }
        }
    }

    private static string? SwitchText(string? value)
    {
        return value?.Trim() switch
        {
            var v when string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) => "Checked",
            var v when string.Equals(v, "false", StringComparison.OrdinalIgnoreCase) => "Unchecked",
            var v => v
        };
    }

    private static ExportCell StarsCell(string? value)
    {
        return int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int stars)
            ? stars >= 1 ? ExportCell.FromNumber(stars) : ExportCell.Empty
            : ExportCell.FromText(value);
    }

    private static ExportCell IntegerOrText(string? value)
    {
        return int.TryParse(value?.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
            ? ExportCell.FromNumber(number)
            : ExportCell.FromText(value);
    }

    private static ExportCell NumberCell(string? value)
    {
        return decimal.TryParse(value?.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal number)
            ? ExportCell.FromNumber(number)
            : ExportCell.FromText(value);
    }

    private static string ExternalName(string type, int id, SurveyExportNames names)
    {
        string? name = EntityDropDowns.Contains(type) ? names.Entities.GetValueOrDefault(id) : names.Persons.GetValueOrDefault(id);
        return name ?? Unknown(id);
    }

    private static string OptionName(SurveyQuestionDto question, int id, SurveyExportNames names)
    {
        string? name = question.Responses.FirstOrDefault(r => r.ResponseId == id)?.Name ?? names.Options.GetValueOrDefault(id);
        return string.IsNullOrWhiteSpace(name) ? Unknown(id) : name.Trim();
    }

    private static bool Lists(SurveyQuestionDto question, int optionId)
    {
        return question.Responses.Any(r => r.ResponseId == optionId);
    }

    private static string Unknown(int id)
    {
        return "#" + id.ToString(CultureInfo.InvariantCulture);
    }
}
