namespace GSS.Business.Helpers;

/// <summary>Values of <see cref="DTOs.SurveyLaunchFormDto.Anonymity"/>.</summary>
public static class SurveyAnonymity
{
    /// <summary>Answers carry the person.</summary>
    public const string No = "No";

    /// <summary>Answers never carry the person.</summary>
    public const string Yes = "Yes";

    /// <summary>The respondent chooses.</summary>
    public const string Optional = "Optional";
}

/// <summary>Values of <see cref="DTOs.SurveyLaunchSavedDto.Completion"/>.</summary>
public static class SurveyCompletionStates
{
    /// <summary>The host was told.</summary>
    public const string Delivered = "Delivered";

    /// <summary>The host will be told by a retry.</summary>
    public const string Pending = "Pending";

    /// <summary>No host is told.</summary>
    public const string None = "None";
}
