using System.Globalization;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyAssignmentCalendarTests
{
    // Expected: periods separated by ';', each "yyyy-MM:date,date".
    [Theory]
    [InlineData("Monthly", "2025-10-05", "2025-12-28", "2025-10:2025-10-31;2025-11:2025-11-30;2025-12:2025-12-31")]
    [InlineData("Monthly", "2028-02-01", "2028-02-10", "2028-02:2028-02-29")]
    [InlineData("Quarterly", "2025-02-10", "2025-08-01", "2025-03:2025-03-31;2025-06:2025-06-30;2025-09:2025-09-30")]
    [InlineData("Term", "2025-01-15", "2025-12-31", "2025-05:2025-05-31;2025-09:2025-09-30;2026-01:2026-01-31")]
    [InlineData("Term", "2025-01-01", "2025-08-31", "2025-04:2025-04-30;2025-08:2025-08-31")]
    [InlineData("Term", "2025-01-01", "2025-03-31", "")]
    [InlineData("One Time Only", "2025-10-05", "2025-12-10", "2025-12:2025-12-31")]
    [InlineData("Weekly", "2025-10-05", "2025-11-02", "2025-10:2025-10-05,2025-10-12,2025-10-19,2025-10-26;2025-11:2025-11-02")]
    [InlineData("Weekly", "2025-10-06", "2025-10-11", "")]
    [InlineData("Bi Weekly", "2025-10-05", "2025-12-14", "2025-10:2025-10-05,2025-10-19;2025-11:2025-11-02,2025-11-16;2025-12:2025-12-07")]
    [InlineData("Bi Weekly", "2025-10-20", "2025-10-31", "")]
    public void Periods_FollowTheFrequency(string frequency, string start, string end, string expected)
    {
        var periods = SurveyAssignmentCalendar.Periods(frequency, Date(start), Date(end));

        Text(periods!).Should().Be(expected);
    }

    [Fact]
    public void UnknownFrequency_IsNull()
    {
        SurveyAssignmentCalendar.Periods("Yearly", Date("2025-01-01"), Date("2025-12-31")).Should().BeNull();
    }

    [Fact]
    public void NamesIgnoreCase()
    {
        SurveyAssignmentCalendar.Periods("bi weekly", Date("2025-10-05"), Date("2025-10-31")).Should().ContainSingle();
    }

    [Theory]
    [InlineData("Monthly", 600)]
    [InlineData("Quarterly", 200)]
    [InlineData("Term", 150)]
    [InlineData("One Time Only", 0)]
    [InlineData("Weekly", 600)]
    [InlineData("Bi Weekly", 600)]
    public void FarEnd_IsCappedAt600Months(string frequency, int count)
    {
        var periods = SurveyAssignmentCalendar.Periods(frequency, Date("2025-01-01"), DateOnly.MaxValue)!;

        periods.Should().HaveCount(count);
        periods.Where(p => string.CompareOrdinal(p.Period, "2074-12") > 0).Should().BeEmpty();
        periods.Select(p => p.Period).Distinct().Should().HaveCount(count);
    }

    [Theory]
    [InlineData("Monthly", "9999-11-01")]
    [InlineData("Quarterly", "9999-11-01")]
    [InlineData("Term", "9999-01-15")]
    [InlineData("One Time Only", "9999-11-01")]
    [InlineData("Weekly", "9999-11-01")]
    [InlineData("Bi Weekly", "9999-11-01")]
    public void LastDatesOfTheCalendar_DoNotThrow(string frequency, string start)
    {
        var periods = SurveyAssignmentCalendar.Periods(frequency, Date(start), DateOnly.MaxValue);

        periods.Should().NotBeNull();
    }

    [Theory]
    [InlineData("Monthly")]
    [InlineData("Weekly")]
    [InlineData("Term")]
    [InlineData("Bi Weekly")]
    public void EndBeforeStart_HasNoPeriods(string frequency)
    {
        SurveyAssignmentCalendar.Periods(frequency, Date("2025-12-01"), Date("2025-01-01")).Should().BeEmpty();
    }

    private static DateOnly Date(string value)
    {
        return DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static string Text(IReadOnlyList<SurveyPeriod> periods)
    {
        return string.Join(';', periods.Select(p =>
            $"{p.Period}:{string.Join(',', p.Dates.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))}"));
    }
}
