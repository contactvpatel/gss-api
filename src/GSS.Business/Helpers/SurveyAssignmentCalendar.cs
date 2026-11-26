using System.Globalization;
using GSS.Business.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// The months a schedule can be assigned for. Monthly, quarterly, term and one-time surveys report on the last day of a
/// month, as in the legacy app. Weekly surveys report on Sundays and bi-weekly ones on a month's first and third
/// Sunday, in both cases only from the schedule's start to its end. No more than 600 months from the start month are
/// offered, so a mistyped end date cannot build millions of dates.
/// </summary>
public static class SurveyAssignmentCalendar
{
    private const int MaxMonths = 600;
    private const int TermMonths = 4;
    private const int DaysInWeek = 7;

    /// <summary>The periods, oldest first, or null when the frequency is unknown.</summary>
    public static IReadOnlyList<SurveyPeriod>? Periods(string frequency, DateOnly start, DateOnly end)
    {
        ArgumentNullException.ThrowIfNull(frequency);

        // Months are counted from year 1, so that arithmetic near the last date of the calendar cannot overflow.
        int first = MonthOf(start);
        int latest = Math.Min(first + MaxMonths - 1, MonthOf(DateOnly.MaxValue));
        int last = Math.Min(MonthOf(end), latest);

        return frequency.ToUpperInvariant() switch
        {
            "MONTHLY" => MonthEnds(Count(first, last, 1)),
            "QUARTERLY" => MonthEnds(Count(QuarterEnd(first), Math.Min(QuarterEnd(MonthOf(end)), latest), 3)),
            "TERM" => MonthEnds(Terms(start, end).TakeWhile(month => month <= latest)),
            "ONE TIME ONLY" => MonthEnds(MonthOf(end) <= latest ? [MonthOf(end)] : []),
            "WEEKLY" => Sundays(start, end, Count(first, last, 1), _ => true),
            "BI WEEKLY" => Sundays(start, end, Count(first, last, 1), week => week is 0 or 2),
            _ => null
        };
    }

    /// <summary>The last month of each whole term of the schedule, counted in months from the start date.</summary>
    private static IEnumerable<int> Terms(DateOnly start, DateOnly end)
    {
        int terms = (MonthOf(end) - MonthOf(start) + 1) / TermMonths;
        // A term ends the day before the same day four months on: in the previous month only when that day is the 1st.
        int firstEnd = MonthOf(start) + (start.Day == 1 ? TermMonths - 1 : TermMonths);
        return Enumerable.Range(0, Math.Max(terms, 0)).Select(term => firstEnd + (term * TermMonths));
    }

    private static IReadOnlyList<SurveyPeriod> MonthEnds(IEnumerable<int> months)
    {
        return [.. months.Select(month => new SurveyPeriod(Name(month), [FirstDay(month).AddDays(DaysIn(month) - 1)]))];
    }

    private static IReadOnlyList<SurveyPeriod> Sundays(
        DateOnly start, DateOnly end, IEnumerable<int> months, Func<int, bool> includeWeek)
    {
        List<SurveyPeriod> periods = [];
        foreach (int month in months)
        {
            var firstDay = FirstDay(month);
            int firstSunday = 1 + ((DaysInWeek - (int)firstDay.DayOfWeek) % DaysInWeek);
            List<DateOnly> dates = [];
            for (int day = firstSunday, week = 0; day <= DaysIn(month); day += DaysInWeek, week++)
            {
                var date = firstDay.AddDays(day - 1);
                if (includeWeek(week) && date >= start && date <= end)
                {
                    dates.Add(date);
                }
            }

            if (dates.Count > 0)
            {
                periods.Add(new SurveyPeriod(Name(month), dates));
            }
        }

        return periods;
    }

    private static IEnumerable<int> Count(int from, int to, int step)
    {
        for (int month = from; month <= to; month += step)
        {
            yield return month;
        }
    }

    private static int MonthOf(DateOnly date)
    {
        return ((date.Year - 1) * 12) + date.Month - 1;
    }

    private static int QuarterEnd(int month)
    {
        return (month / 3 * 3) + 2;
    }

    private static DateOnly FirstDay(int month)
    {
        return new DateOnly((month / 12) + 1, (month % 12) + 1, 1);
    }

    private static int DaysIn(int month)
    {
        return DateTime.DaysInMonth((month / 12) + 1, (month % 12) + 1);
    }

    private static string Name(int month)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{(month / 12) + 1:D4}-{(month % 12) + 1:D2}");
    }
}
