using GSS.Core.Entities;

namespace GSS.Business.Helpers;

/// <summary>
/// A survey's questions as the renderer draws them: in order, grouped into stretches of questions of one section (a
/// section may have more than one stretch). Branches are decided by stretch: a rule is decided at the last stretch
/// holding one of its condition questions, and goes on at the target section's first stretch after it.
/// </summary>
public sealed class SurveySectionLayout
{
    private readonly IReadOnlyList<(int? SectionId, IReadOnlySet<int> QuestionIds)> _stretches;

    private SurveySectionLayout(IReadOnlyList<(int? SectionId, IReadOnlySet<int> QuestionIds)> stretches)
    {
        _stretches = stretches;
    }

    /// <summary>The layout of the survey's questions, ordered as stored (question order, then ID).</summary>
    public static SurveySectionLayout From(IEnumerable<SurveyTemplate> templates)
    {
        ArgumentNullException.ThrowIfNull(templates);

        List<(int? SectionId, HashSet<int> QuestionIds)> stretches = [];
        foreach (var template in templates.OrderBy(t => t.QuestionOrder).ThenBy(t => t.Id))
        {
            if (stretches.Count == 0 || stretches[^1].SectionId != template.SectionId)
            {
                stretches.Add((template.SectionId, []));
            }

            stretches[^1].QuestionIds.Add(template.QuestionId);
        }

        return new SurveySectionLayout([.. stretches.Select(s => (s.SectionId, (IReadOnlySet<int>)s.QuestionIds))]);
    }

    /// <summary>True when a question on the survey is in the section.</summary>
    public bool HasSection(int sectionId)
    {
        return _stretches.Any(s => s.SectionId == sectionId);
    }

    /// <summary>True when one of the questions is in the section.</summary>
    public bool SectionHoldsAny(int sectionId, IEnumerable<int> questionIds)
    {
        ArgumentNullException.ThrowIfNull(questionIds);
        var asked = questionIds.ToHashSet();
        return _stretches.Any(s => s.SectionId == sectionId && s.QuestionIds.Overlaps(asked));
    }

    /// <summary>
    /// True when the section has a stretch after the last stretch holding one of the questions, so a rule on them can go
    /// on there. False when none of the questions is on the survey.
    /// </summary>
    public bool ComesAfter(int sectionId, IEnumerable<int> questionIds)
    {
        ArgumentNullException.ThrowIfNull(questionIds);
        var asked = questionIds.ToHashSet();
        int source = -1;
        for (int i = 0; i < _stretches.Count; i++)
        {
            if (_stretches[i].QuestionIds.Overlaps(asked))
            {
                source = i;
            }
        }

        if (source < 0)
        {
            return false;
        }

        for (int i = source + 1; i < _stretches.Count; i++)
        {
            if (_stretches[i].SectionId == sectionId)
            {
                return true;
            }
        }

        return false;
    }
}
