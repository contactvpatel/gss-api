using System.ComponentModel.DataAnnotations;

namespace GSS.Util.Models;

/// <summary>
/// Settings of the survey drop downs filled from MIS (Pujya Saint and KathaSevak), whichever way the survey was opened.
/// </summary>
public class SurveyDropDownOptions
{
    /// <summary>MIS person list holding the Pujya Saints (legacy <c>pListCode</c>).</summary>
    [Required]
    public string PujyaSaintListCode { get; set; } = "NA201";

    /// <summary>MIS category of that list (legacy <c>sCatId</c>).</summary>
    [Range(1, int.MaxValue)]
    public int PujyaSaintCategoryId { get; set; } = 37;

    /// <summary>Name of the MIS role whose holders the KathaSevak drop down lists.</summary>
    [Required]
    public string KathaSevakRoleName { get; set; } = "Katha Sevak";
}
