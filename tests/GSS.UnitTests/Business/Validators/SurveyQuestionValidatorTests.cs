using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SurveyQuestionValidatorTests
{
    private readonly AddSurveyQuestionsDtoValidator _add = new();
    private readonly UpdateSurveyQuestionDtoValidator _update = new();
    private readonly SurveyLayoutDtoValidator _layout = new();

    [Fact]
    public void Add_AcceptsUpTo1000DistinctQuestions()
    {
        _add.Validate(new AddSurveyQuestionsDto { QuestionIds = [.. Enumerable.Range(1, 1000)] }).IsValid.Should().BeTrue();
        _add.Validate(new AddSurveyQuestionsDto { QuestionIds = [1], SectionId = 3 }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 1, 1 })]
    [InlineData(new[] { 0 })]
    public void Add_RejectsEmptyDuplicateOrNonPositiveQuestions(int[] ids)
    {
        _add.Validate(new AddSurveyQuestionsDto { QuestionIds = ids }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Add_RejectsNullTooManyQuestionsAndABadSection()
    {
        _add.Validate(new AddSurveyQuestionsDto { QuestionIds = null! }).IsValid.Should().BeFalse();
        _add.Validate(new AddSurveyQuestionsDto { QuestionIds = [.. Enumerable.Range(1, 1001)] }).IsValid.Should().BeFalse();
        _add.Validate(new AddSurveyQuestionsDto { QuestionIds = [1], SectionId = 0 }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Update_NeedsBothSettings_SoAnOmittedFieldNeverResetsThem()
    {
        _update.Validate(new UpdateSurveyQuestionDto { IsMandatory = false, Validations = [] }).IsValid.Should().BeTrue();
        _update.Validate(new UpdateSurveyQuestionDto { Validations = [] }).IsValid.Should().BeFalse();
        _update.Validate(new UpdateSurveyQuestionDto { IsMandatory = true }).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Update_ChecksRemarksAndEachValidation()
    {
        Check([Input(1, new string('m', 500))], new string('r', 250)).Should().BeTrue();
        Check([Input(1, "m")], new string('r', 251)).Should().BeFalse();
        Check([null!]).Should().BeFalse();
        Check([Input(1, "m"), Input(1, "n")]).Should().BeFalse();
        Check([Input(0, "m")]).Should().BeFalse();
        Check([Input(1, " ")]).Should().BeFalse();
        Check([Input(1, null!)]).Should().BeFalse();
        Check([Input(1, new string('m', 501))]).Should().BeFalse();
    }

    [Fact]
    public void Update_RefusesRemarksTheColumnCannotStore()
    {
        Check([], "Caf\u00e9 \u2013 \u201cok\u201d \u20ac\r\nsecond line").Should().BeTrue();
        Check([], "\u0aa8\u0abf\u0aaf\u0aae").Should().BeFalse("Gujarati text would be stored as question marks");
        Check([], "ok \U0001F600").Should().BeFalse();
    }

    [Fact]
    public void Layout_AcceptsNoRows_AndRowsOfOneToThree()
    {
        _layout.Validate(new SurveyLayoutDto()).IsValid.Should().BeTrue();
        _layout.Validate(Layout(Row(null, 1), Row(3, 2, 3), Row(3, 4, 5, 6))).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Layout_RejectsNullsEmptyOrWideRowsAndBadIds()
    {
        _layout.Validate(new SurveyLayoutDto { Rows = null! }).IsValid.Should().BeFalse();
        _layout.Validate(Layout(Row(null, 1), null!)).IsValid.Should().BeFalse();
        _layout.Validate(Layout(new SurveyLayoutRowDto { SurveyTemplateIds = null! })).IsValid.Should().BeFalse();
        _layout.Validate(Layout(Row(null))).IsValid.Should().BeFalse();
        _layout.Validate(Layout(Row(null, 1, 2, 3, 4))).IsValid.Should().BeFalse();
        _layout.Validate(Layout(Row(null, 0))).IsValid.Should().BeFalse();
        _layout.Validate(Layout(Row(0, 1))).IsValid.Should().BeFalse();
    }

    private static SurveyLayoutRowDto Row(int? sectionId, params int[] ids)
    {
        return new SurveyLayoutRowDto { SectionId = sectionId, SurveyTemplateIds = ids };
    }

    private static SurveyLayoutDto Layout(params SurveyLayoutRowDto[] rows)
    {
        return new SurveyLayoutDto { Rows = rows };
    }

    private bool Check(IReadOnlyList<SurveyQuestionValidationInputDto> validations, string? remarks = null)
    {
        return _update.Validate(new UpdateSurveyQuestionDto { IsMandatory = true, Remarks = remarks, Validations = validations }).IsValid;
    }

    private static SurveyQuestionValidationInputDto Input(int expressionId, string message)
    {
        return new SurveyQuestionValidationInputDto { RegularExpressionId = expressionId, ValidationMessage = message };
    }
}
