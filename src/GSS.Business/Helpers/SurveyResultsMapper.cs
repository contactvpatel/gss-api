using System.Globalization;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// Turns a survey's added-up answers into its response summary: one entry per current question, in survey order,
/// filled by the question's kind (<see cref="SurveyResultKinds"/>). Pure: no I/O.
/// </summary>
public static class SurveyResultsMapper
{
    /// <summary>External drop downs list this many organizations or people; the rest are counted together.</summary>
    public const int ExternalTop = 10;

    /// <summary>A latest answer is cut to this many characters.</summary>
    public const int LatestLength = 200;

    private const string Ellipsis = "…";

    /// <summary>The positions of a slider without options, as the form draws it.</summary>
    private const int SliderPositions = 5;

    /// <summary>External drop downs whose IDs are organizations named in <c>dbo.MisEntity</c>.</summary>
    private static readonly HashSet<string> EntityDropDowns = new(StringComparer.OrdinalIgnoreCase)
    {
        SurveyExternalOptionsService.RegionDropDown,
        SurveyExternalOptionsService.CenterDropDown,
        SurveyExternalOptionsService.ZoneDropDown
    };

    /// <summary>Builds the summary.</summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="questions">The survey's current questions, in survey order.</param>
    /// <param name="sectionNames">Section names by ID.</param>
    /// <param name="aggregate">The survey's answers, added up.</param>
    public static SurveyResultsSummaryDto Map(
        int surveyId,
        IReadOnlyList<SurveyQuestionDto> questions,
        IReadOnlyDictionary<int, string> sectionNames,
        SurveyResultsAggregate aggregate)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(sectionNames);
        ArgumentNullException.ThrowIfNull(aggregate);

        var rows = new Rows(aggregate);
        return new SurveyResultsSummaryDto
        {
            SurveyId = surveyId,
            ResponseCount = aggregate.ResponseCount,
            // Legacy datetime as stored, sent as UTC (as the answer records are).
            LastResponseAt = aggregate.LastResponseAt is { } last ? DateTime.SpecifyKind(last, DateTimeKind.Utc) : null,
            Questions = [.. questions.Select(q => MapQuestion(q, sectionNames, rows))]
        };
    }

    private static SurveyResultQuestionDto MapQuestion(SurveyQuestionDto question, IReadOnlyDictionary<int, string> sectionNames, Rows rows)
    {
        string kind = SurveyResultKinds.For(question.QuestionTypeName);
        int id = question.QuestionId;
        var result = new SurveyResultQuestionDto
        {
            SurveyTemplateId = question.SurveyTemplateId,
            QuestionId = id,
            Name = question.Name,
            QuestionTypeName = question.QuestionTypeName,
            SectionId = question.SectionId,
            SectionName = question.SectionId is { } section ? sectionNames.GetValueOrDefault(section) : null,
            AnsweredCount = rows.Answered.GetValueOrDefault(id),
            Kind = kind
        };

        return kind switch
        {
            SurveyResultKinds.Choice => result with { Options = Options(question, rows.Responses[id]) },
            SurveyResultKinds.Scale => result with { Options = ScaleOptions(question, rows) },
            SurveyResultKinds.MultiChoice => result with { Options = Options(question, rows.ListItems[id]) },
            SurveyResultKinds.Switch => result with { Options = SwitchOptions(question, rows) },
            SurveyResultKinds.Stars => StarsResult(result, question, rows.Values[id]),
            SurveyResultKinds.Ranking => result with { Ranking = Ranking(question, rows.Positions[id]) },
            SurveyResultKinds.Number => NumberResult(result, question, rows),
            SurveyResultKinds.Text => result with { Latest = Latest(rows.Latest[id]) },
            SurveyResultKinds.External => ExternalResult(result, question, rows.Responses[id]),
            _ => result
        };
    }

    /// <summary>Offered options in display order (zero counts kept), then answered ones no longer offered, by ID.</summary>
    private static List<SurveyResultOptionDto> Options(SurveyQuestionDto question, IEnumerable<OptionCountRow> counts)
    {
        var byId = counts.ToDictionary(c => c.ResponseId);
        var offered = question.Responses.OrderBy(r => r.DisplayOrder).ThenBy(r => r.ResponseId).DistinctBy(r => r.ResponseId).ToList();
        var offeredIds = offered.Select(r => r.ResponseId).ToHashSet();

        return
        [
            .. offered.Select(r => new SurveyResultOptionDto
            {
                ResponseId = r.ResponseId,
                Name = r.Name,
                Count = byId.TryGetValue(r.ResponseId, out var row) ? row.Count : 0,
                Offered = true
            }),
            .. byId.Values.Where(c => !offeredIds.Contains(c.ResponseId)).OrderBy(c => c.ResponseId).Select(c => new SurveyResultOptionDto
            {
                ResponseId = c.ResponseId,
                Name = string.IsNullOrWhiteSpace(c.ResponseName) ? ById(c.ResponseId) : c.ResponseName,
                Count = c.Count,
                Offered = false
            })
        ];
    }

    /// <summary>
    /// A scale's options; a slider without options stores its position (1 to 5) as the value, so its positions are
    /// listed instead, named by number (no option ID), before any option it no longer offers.
    /// </summary>
    private static List<SurveyResultOptionDto> ScaleOptions(SurveyQuestionDto question, Rows rows)
    {
        var options = Options(question, rows.Responses[question.QuestionId]);
        if (question.Responses.Count > 0)
        {
            return options;
        }

        var counts = rows.Values[question.QuestionId].ToDictionary(v => v.Value, v => v.Count, StringComparer.Ordinal);
        return
        [
            .. Enumerable.Range(1, SliderPositions).Select(position =>
            {
                string name = position.ToString(CultureInfo.InvariantCulture);
                return new SurveyResultOptionDto { ResponseId = 0, Name = name, Count = counts.GetValueOrDefault(name), Offered = true };
            }),
            .. options
        ];
    }

    /// <summary>
    /// The Checked and Unchecked options. An answer is stored as <c>true</c> / <c>false</c>; a legacy row may hold the
    /// option's ID instead, and both count.
    /// </summary>
    private static List<SurveyResultOptionDto> SwitchOptions(SurveyQuestionDto question, Rows rows)
    {
        var values = rows.Values[question.QuestionId].ToDictionary(v => v.Value, v => v.Count, StringComparer.Ordinal);
        return
        [
            .. Options(question, rows.Responses[question.QuestionId]).Select(option => option.Name.Trim() switch
            {
                var name when name.Equals("Checked", StringComparison.OrdinalIgnoreCase) =>
                    option with { Count = option.Count + values.GetValueOrDefault("true") },
                var name when name.Equals("Unchecked", StringComparison.OrdinalIgnoreCase) =>
                    option with { Count = option.Count + values.GetValueOrDefault("false") },
                _ => option
            })
        ];
    }

    /// <summary>Counts per number of stars (1 to the question's most); 0 and other values are no answer.</summary>
    private static SurveyResultQuestionDto StarsResult(SurveyResultQuestionDto result, SurveyQuestionDto question, IEnumerable<ValueCountRow> values)
    {
        // As the form draws it: one symbol per option, else as many as the settings say.
        int slots = question.Responses.Count > 0 ? question.Responses.Count : QuestionSettings.RatingCount(question.Settings);
        int[] distribution = new int[slots];
        foreach (var value in values)
        {
            if (int.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int stars) && stars >= 1 && stars <= slots)
            {
                distribution[stars - 1] += value.Count;
            }
        }

        int answered = distribution.Sum();
        decimal average = answered == 0
            ? 0m
            : Math.Round(distribution.Select((count, i) => (decimal)count * (i + 1)).Sum() / answered, 2, MidpointRounding.AwayFromZero);
        return result with
        {
            AnsweredCount = answered,
            Stars = new SurveyResultStarsDto { Average = average, Distribution = distribution }
        };
    }

    /// <summary>Average positions, best first; named from the question's options, else the stored name, else the ID.</summary>
    private static List<SurveyResultRankDto> Ranking(SurveyQuestionDto question, IEnumerable<PositionRow> positions)
    {
        var names = question.Responses.DistinctBy(r => r.ResponseId).ToDictionary(r => r.ResponseId, r => r.Name);
        return
        [
            .. positions
                .Select(p => new SurveyResultRankDto
                {
                    ResponseId = p.ResponseId,
                    Name = names.GetValueOrDefault(p.ResponseId) ?? (string.IsNullOrWhiteSpace(p.ResponseName) ? ById(p.ResponseId) : p.ResponseName),
                    AveragePosition = Math.Round(p.AveragePosition, 2, MidpointRounding.AwayFromZero)
                })
                .OrderBy(r => r.AveragePosition)
                .ThenBy(r => r.ResponseId)
        ];
    }

    private static SurveyResultQuestionDto NumberResult(SurveyResultQuestionDto result, SurveyQuestionDto question, Rows rows)
    {
        string type = question.QuestionTypeName.Trim();
        bool isCurrency = type.Equals(QuestionTypeNames.Currency, StringComparison.OrdinalIgnoreCase);
        bool isWhole = type.Equals(QuestionTypeNames.Number, StringComparison.OrdinalIgnoreCase);
        var stats = rows.Numbers.GetValueOrDefault(question.QuestionId);
        return result with
        {
            Numbers = stats is null ? null : new SurveyResultNumbersDto { Average = stats.Average, Min = stats.Min, Max = stats.Max },
            CurrencyCode = isCurrency ? question.Settings?.CurrencyCode?.Trim() is { Length: > 0 } code ? code : "USD" : null,
            DecimalPlaces = isWhole ? 0 : QuestionSettings.DecimalPlaces(question.Settings),
            Latest = Latest(rows.Latest[question.QuestionId])
        };
    }

    /// <summary>The most chosen, named from MIS's organizations when the type has them, else by ID; the rest counted.</summary>
    private static SurveyResultQuestionDto ExternalResult(SurveyResultQuestionDto result, SurveyQuestionDto question, IEnumerable<OptionCountRow> counts)
    {
        bool named = EntityDropDowns.Contains(question.QuestionTypeName.Trim());
        var ordered = counts.OrderByDescending(c => c.Count).ThenBy(c => c.ResponseId).ToList();
        return result with
        {
            Options =
            [
                .. ordered.Take(ExternalTop).Select(c => new SurveyResultOptionDto
                {
                    ResponseId = c.ResponseId,
                    Name = named && !string.IsNullOrWhiteSpace(c.EntityName) ? c.EntityName : ById(c.ResponseId),
                    Count = c.Count,
                    Offered = true
                })
            ],
            OtherCount = ordered.Skip(ExternalTop).Sum(c => c.Count)
        };
    }

    private static List<string> Latest(IEnumerable<LatestValueRow> rows)
    {
        return [.. rows.Select(r => r.Value.Length > LatestLength ? string.Concat(r.Value.AsSpan(0, LatestLength), Ellipsis) : r.Value)];
    }

    private static string ById(int id)
    {
        return "#" + id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The aggregate's rows by question.</summary>
    private sealed class Rows(SurveyResultsAggregate aggregate)
    {
        public Dictionary<int, int> Answered { get; } = aggregate.Answered.GroupBy(r => r.QuestionId).ToDictionary(g => g.Key, g => g.Sum(r => r.Count));

        public ILookup<int, OptionCountRow> Responses { get; } = aggregate.Responses.ToLookup(r => r.QuestionId);

        public ILookup<int, ValueCountRow> Values { get; } = aggregate.Values.ToLookup(r => r.QuestionId);

        public ILookup<int, OptionCountRow> ListItems { get; } = aggregate.ListItems.ToLookup(r => r.QuestionId);

        public ILookup<int, PositionRow> Positions { get; } = aggregate.Positions.ToLookup(r => r.QuestionId);

        public Dictionary<int, NumberStatsRow> Numbers { get; } = aggregate.Numbers.GroupBy(r => r.QuestionId).ToDictionary(g => g.Key, g => g.First());

        public ILookup<int, LatestValueRow> Latest { get; } = aggregate.Latest.ToLookup(r => r.QuestionId);
    }
}
