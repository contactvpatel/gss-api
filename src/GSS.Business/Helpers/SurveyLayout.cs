using GSS.Business.DTOs;
using GSS.Business.Models;
using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>
/// How a survey's questions form rows of one to <see cref="MaxQuestionsPerRow"/>, and what a saved layout may look like. Stored as
/// <c>QuestionOrder</c> (across the survey), <c>SectionId</c> and <c>LayoutRow</c>; a section has no order of its own.
/// </summary>
public static class SurveyLayout
{
    /// <summary>Most questions shown side by side.</summary>
    public const int MaxQuestionsPerRow = 3;

    /// <summary>
    /// The rows of the templates, in survey order. Tolerates legacy data and legacy edits: a question joins the row
    /// before it only when that row is not full and its questions have the same non-null <c>LayoutRow</c> and the same
    /// section.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<SurveyTemplate>> ToRows(IReadOnlyList<SurveyTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);

        List<List<SurveyTemplate>> rows = [];
        foreach (var template in templates.OrderBy(t => t.QuestionOrder).ThenBy(t => t.SurveyTemplateId))
        {
            var last = rows.Count == 0 ? null : rows[^1];
            if (last is { Count: < MaxQuestionsPerRow }
                && template.LayoutRow is not null
                && last[0].LayoutRow == template.LayoutRow
                && last[0].SectionId == template.SectionId)
            {
                last.Add(template);
            }
            else
            {
                rows.Add([template]);
            }
        }

        return rows;
    }

    /// <summary>
    /// What is wrong with a layout (row sizes already validated), or null: it names each of the survey's
    /// questions exactly once (else the survey changed meanwhile), keeps a section's rows together (a section already
    /// split in the stored order, as the legacy app can leave it, may stay split but not into more parts), and uses a
    /// section of the department or the one its questions already have.
    /// </summary>
    public static RuleViolation? Check(
        SurveyLayoutDto layout, IReadOnlyList<SurveyTemplate> current, IReadOnlySet<int> departmentSectionIds)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(departmentSectionIds);

        var byId = current.ToDictionary(t => t.SurveyTemplateId);
        int[] ids = [.. layout.Rows.SelectMany(r => r.SurveyTemplateIds)];
        if (ids.Length != byId.Count || ids.Distinct().Count() != ids.Length || !ids.All(byId.ContainsKey))
        {
            return RuleViolation.Conflict("The survey's questions changed. Reload and try again.");
        }

        var storedRuns = SectionRuns(current.OrderBy(t => t.QuestionOrder).ThenBy(t => t.SurveyTemplateId).Select(t => t.SectionId));
        if (SectionRuns(layout.Rows.Select(r => r.SectionId))
            .GroupBy(section => section)
            .Any(runs => runs.Count() > Math.Max(1, storedRuns.Count(section => section == runs.Key))))
        {
            return RuleViolation.Invalid("The rows of a section must follow each other.");
        }

        foreach (var row in layout.Rows)
        {
            if (row.SectionId is { } sectionId
                && !departmentSectionIds.Contains(sectionId)
                && row.SurveyTemplateIds.Any(id => byId[id].SectionId != sectionId))
            {
                return RuleViolation.Invalid($"Section {sectionId} does not exist in the survey's department.");
            }
        }

        return null;
    }

    /// <summary>Applies a checked layout to the templates and returns the ones whose stored values changed.</summary>
    public static IReadOnlyList<SurveyTemplate> Apply(SurveyLayoutDto layout, IReadOnlyList<SurveyTemplate> current)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(current);

        var byId = current.ToDictionary(t => t.SurveyTemplateId);
        List<SurveyTemplate> changed = [];
        int order = 0;
        for (int i = 0; i < layout.Rows.Count; i++)
        {
            var row = layout.Rows[i];
            int? layoutRow = row.SurveyTemplateIds.Count > 1 ? i + 1 : null;
            foreach (int id in row.SurveyTemplateIds)
            {
                var template = byId[id];
                order++;
                if (template.QuestionOrder == order && template.LayoutRow == layoutRow && template.SectionId == row.SectionId)
                {
                    continue;
                }

                template.QuestionOrder = order;
                template.LayoutRow = layoutRow;
                template.SectionId = row.SectionId;
                changed.Add(template);
            }
        }

        return changed;
    }

    /// <summary>The section of each unbroken stretch of the sequence, so a section split in two appears twice.</summary>
    private static List<int?> SectionRuns(IEnumerable<int?> sections)
    {
        List<int?> runs = [];
        foreach (int? section in sections)
        {
            if (runs.Count == 0 || runs[^1] != section)
            {
                runs.Add(section);
            }
        }

        return runs;
    }
}
