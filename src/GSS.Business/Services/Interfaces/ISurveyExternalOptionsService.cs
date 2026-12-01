using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Choices of the drop downs filled from MIS when a survey is answered: Region, Center and Zone (the entities the
/// respondent's position looks after, walked down to that level), KathaSevak (holders of the Katha Sevak role there)
/// and Pujya Saint (a MIS person list), as the old answer form built them.
/// </summary>
public interface ISurveyExternalOptionsService
{
    /// <summary>
    /// The choices of each MIS drop down among the questions, by question ID. Questions of other types are left out;
    /// a position-based list is empty without a position.
    /// </summary>
    Task<IReadOnlyDictionary<int, IReadOnlyList<SurveyExternalOptionDto>>> GetAsync(
        IReadOnlyList<SurveyQuestionDto> questions, int? positionId, CancellationToken cancellationToken = default);
}
