namespace GSS.Business.Models;

/// <summary>A month a survey can be assigned for (<c>yyyy-MM</c>) and the dates reported on in it, oldest first.</summary>
public sealed record SurveyPeriod(string Period, IReadOnlyList<DateOnly> Dates);
