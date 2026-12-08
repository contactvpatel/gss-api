using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyProgressServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;
    private const int SubType = 3;
    private const int Event = 1;
    private const int KaryakarReport = 2;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyTemplateRepository> _templates = new();
    private readonly Mock<ISurveyFieldRuleRepository> _rules = new();
    private readonly Mock<ISurveyFieldRuleConditionRepository> _conditions = new();
    private readonly Mock<ISurveyFieldRuleActionRepository> _actions = new();
    private readonly Mock<ISurveyFieldRuleBranchRepository> _branches = new();
    private readonly Mock<ISurveyFieldRuleEffectRepository> _effects = new();
    private readonly Mock<ISurveyDesignRepository> _designs = new();
    private readonly SurveyProgressService _service;

    /// <summary>A survey ready to publish; tests break one thing.</summary>
    private readonly Survey _survey = new()
    {
        SurveyId = SurveyId,
        DepartmentId = Department,
        SurveySubTypeId = SubType,
        SurveyAssignmentTypeId = Event
    };

    private readonly List<SurveySubTypeOwner> _subTypes = [new() { SurveySubTypeId = SubType, DepartmentId = Department }];
    private readonly List<SurveyTemplate> _stored = [new() { SurveyTemplateId = 1, SurveyId = SurveyId, QuestionId = 8 }];
    private readonly List<SurveyFieldRule> _storedRules = [];
    private readonly List<SurveyFieldRuleCondition> _storedConditions = [];
    private readonly List<SurveyFieldRuleAction> _storedActions = [];
    private readonly List<SurveyFieldRuleBranch> _storedBranches = [];
    private readonly List<SurveyFieldRuleEffect> _storedEffects = [];
    private readonly List<SurveyQuestionInfo> _questions =
        [new() { QuestionId = 8, Name = "Colour", QuestionTypeName = "Text Box" }];
    private readonly List<QuestionOption> _options = [];

    public SurveyProgressServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _surveys.Setup(r => r.UpdateActiveAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.FindActiveSubTypeOwnersAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _subTypes);
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyCode { GroupName = "SurveyAssignmentTypeId", CodeId = Event, Name = "Event" },
            new SurveyCode { GroupName = "SurveyAssignmentTypeId", CodeId = KaryakarReport, Name = "Karyakar Report" }
        ]);
        _surveys.Setup(r => r.GetStepCountsAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(new SurveyStepCounts());
        _templates.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _stored);
        _templates.Setup(r => r.GetQuestionInfosAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _questions);
        _templates.Setup(r => r.GetQuestionOptionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _options);
        _rules.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedRules);
        _conditions.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedConditions);
        _actions.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedActions);
        _branches.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedBranches);
        _effects.Setup(r => r.GetByRulesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _storedEffects);
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyProgressService(
            _surveys.Object, _templates.Object, _rules.Object, _conditions.Object, _actions.Object, _branches.Object, _effects.Object,
            _designs.Object,
            unitOfWork.Object,
            NullLogger<SurveyProgressService>.Instance);
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.PublishAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.UnpublishAsync(404)).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task GetAsync_ReadySurvey_ListsEveryStep_AndCanPublish()
    {
        var progress = (await _service.GetAsync(SurveyId)).Value;

        progress.CanPublish.Should().BeTrue();
        progress.IsActive.Should().BeFalse();
        progress.Steps.Select(s => (s.Key, s.Applicable, s.BlocksPublishing, s.Status)).Should().Equal(
            ("basicInfo", true, true, "complete"),
            ("questions", true, true, "complete"),
            ("rules", true, true, "optional"),
            ("languages", true, true, "optional"),
            ("schedule", false, false, "optional"),
            ("owners", false, false, "optional"),
            ("coverage", false, false, "optional"),
            ("design", true, false, "optional"));
        progress.Steps.SelectMany(s => s.Issues).Should().BeEmpty();
        _surveys.Verify(r => r.GetStepCountsAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(SubType, 31)]
    [InlineData(4, Department)]
    public async Task SubTypeNoLongerActiveInTheDepartment_Blocks(int activeSubType, int departmentId)
    {
        _subTypes[0] = new SurveySubTypeOwner { SurveySubTypeId = activeSubType, DepartmentId = departmentId };

        await AssertBlockedAsync("basicInfo", "The survey sub-type is no longer active in the survey's department.");
    }

    [Fact]
    public async Task NoQuestions_Blocks()
    {
        _stored.Clear();

        await AssertBlockedAsync("questions", "The survey has no questions.");
    }

    [Theory]
    [InlineData("Drop Down")]
    [InlineData("Multiple CheckBox")]
    [InlineData("Multiple Radio Button")]
    [InlineData("Single Checkbox")]
    [InlineData("Rating Options")]
    [InlineData("Rating Slider")]
    [InlineData("Ranking")]
    public async Task ChoiceQuestionWithoutResponses_Blocks(string type)
    {
        _questions[0] = new SurveyQuestionInfo { QuestionId = 8, Name = "Colour", QuestionTypeName = type };

        await AssertBlockedAsync("questions", "Question 'Colour' has no responses.");
    }

    [Fact]
    public async Task ChoiceQuestionWithAResponse_IsComplete()
    {
        _questions[0] = new SurveyQuestionInfo { QuestionId = 8, Name = "Colour", QuestionTypeName = "Drop Down" };
        _options.Add(new QuestionOption { QuestionId = 8, ResponseId = 6 });

        (await StepAsync("questions")).Status.Should().Be("complete");
    }

    [Theory]
    [InlineData("Text Box")]
    [InlineData("Region Drop Down")]
    [InlineData("Rating Star")]
    public async Task QuestionThatTakesNoResponses_IsComplete(string type)
    {
        _questions[0] = new SurveyQuestionInfo { QuestionId = 8, Name = "Colour", QuestionTypeName = type };

        (await StepAsync("questions")).Status.Should().Be("complete");
    }

    [Fact]
    public async Task RuleUsingAResponseTheQuestionNoLongerOffers_Blocks()
    {
        _options.Add(new QuestionOption { QuestionId = 8, ResponseId = 6 });
        AddRule(70, "a");
        AddCondition(70, 8, responseId: 5);
        AddAction(70, 8);

        await AssertBlockedAsync("rules", "Rule 'a' uses a response that its question no longer offers.");
    }

    [Fact]
    public async Task RuleUsingAnOfferedResponse_IsComplete()
    {
        _options.Add(new QuestionOption { QuestionId = 8, ResponseId = 6 });
        AddRule(70, "a");
        AddCondition(70, 8, responseId: 6);
        AddAction(70, 8);

        (await StepAsync("rules")).Status.Should().Be("complete");
    }

    [Fact]
    public async Task CompleteRule_IsComplete()
    {
        AddRule(70, "a");
        AddCondition(70, 8);
        AddAction(70, 8);

        var step = await StepAsync("rules");

        step.Status.Should().Be("complete");
        step.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task BrokenRules_Block_NamingEachProblem()
    {
        AddRule(70, "empty");
        AddRule(71, "stray");
        AddCondition(71, 8);
        AddAction(71, 99);

        await AssertBlockedAsync(
            "rules",
            "Rule 'empty' has no condition.",
            "Rule 'empty' has no action.",
            "Rule 'stray' uses a question that is not on the survey.");
    }

    [Fact]
    public async Task RuleWithOnlyABranch_HasAnAction()
    {
        _stored.Add(new SurveyTemplate { SurveyTemplateId = 2, SurveyId = SurveyId, QuestionId = 9, QuestionOrder = 2, SectionId = 200 });
        AddRule(70, "jump");
        AddCondition(70, 8);
        AddBranch(70, "GoToSection", 200);

        var step = await StepAsync("rules");

        step.Status.Should().Be("complete");
        step.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task RuleWithOnlyAnEffect_HasAnAction()
    {
        _stored.Add(new SurveyTemplate { SurveyTemplateId = 2, SurveyId = SurveyId, QuestionId = 9, QuestionOrder = 2 });
        AddRule(70, "require");
        AddCondition(70, 8);
        AddEffect(70, "Require", 9);

        var step = await StepAsync("rules");

        step.Status.Should().Be("complete");
        step.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task BrokenEffects_Block_NamingEachProblem()
    {
        _stored.Add(new SurveyTemplate { SurveyTemplateId = 2, SurveyId = SurveyId, QuestionId = 9, QuestionOrder = 2 });
        _options.Add(new QuestionOption { QuestionId = 9, ResponseId = 6 });
        AddRule(70, "gone");
        AddCondition(70, 8);
        AddEffect(70, "Disable", 99);
        AddRule(71, "stale");
        AddCondition(71, 8);
        AddEffect(71, "SetValue", 9, responseId: 5);

        await AssertBlockedAsync(
            "rules",
            "Rule 'gone' uses a question that is not on the survey.",
            "Rule 'stale' uses a response that its question no longer offers.");
    }

    [Fact]
    public async Task BrokenBranches_Block_NamingEachProblem()
    {
        // Question 8 has no section; question 9 (in section 200) was moved before it after the rule was saved.
        _stored.Add(new SurveyTemplate { SurveyTemplateId = 2, SurveyId = SurveyId, QuestionId = 9, QuestionOrder = -1, SectionId = 200 });
        AddRule(70, "gone");
        AddCondition(70, 8);
        AddBranch(70, "ShowSection", 300);
        AddRule(71, "back");
        AddCondition(71, 8);
        AddBranch(71, "GoToSection", 200);

        await AssertBlockedAsync(
            "rules",
            "Rule 'gone' uses a section that is not on the survey.",
            "Rule 'back' goes to a section that does not come after its questions.");
    }

    [Fact]
    public async Task DisabledBrokenRule_DoesNotBlock()
    {
        AddRule(70, "off", active: false);
        AddCondition(70, 99);
        AddAction(70, 8);

        var step = await StepAsync("rules");

        step.Status.Should().Be("complete");
        step.Issues.Should().BeEmpty();
    }

    [Fact]
    public async Task RuleWithAConditionOnAnotherQuestion_Blocks()
    {
        AddRule(70, "a");
        AddCondition(70, 99);
        AddAction(70, 8);

        await AssertBlockedAsync("rules", "Rule 'a' uses a question that is not on the survey.");
    }

    [Fact]
    public async Task MultiLanguageWithoutAPrimaryLanguage_Blocks()
    {
        _survey.EnableMultiLanguage = true;

        await AssertBlockedAsync("languages", "Multi-language is on without a primary language.");
    }

    [Fact]
    public async Task MultiLanguageWithAPrimaryLanguage_IsComplete()
    {
        _survey.EnableMultiLanguage = true;
        _survey.PrimaryLanguageId = 64;

        (await StepAsync("languages")).Status.Should().Be("complete");
    }

    [Fact]
    public async Task KaryakarReportWithoutScheduleOwnerOrCoverage_CannotPublish()
    {
        _survey.SurveyAssignmentTypeId = KaryakarReport;

        var progress = (await _service.GetAsync(SurveyId)).Value;

        progress.CanPublish.Should().BeFalse();
        progress.Steps.Skip(4).Take(3).Select(s => (s.Key, s.Applicable, s.BlocksPublishing, s.Status, s.Issues.Single())).Should().Equal(
            ("schedule", true, true, "incomplete", "The survey has no schedule."),
            ("owners", true, true, "incomplete", "The survey needs exactly one primary owner."),
            ("coverage", true, true, "incomplete", "The survey has no coverage."));
        var published = await _service.PublishAsync(SurveyId);
        published.IsConflict.Should().BeTrue();
        published.ErrorMessage.Should().Be(
            "The survey can't be published: The survey has no schedule. The survey needs exactly one primary owner. "
            + "The survey has no coverage.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task CompleteKaryakarReport_CanPublish()
    {
        _survey.SurveyAssignmentTypeId = KaryakarReport;
        _surveys.Setup(r => r.GetStepCountsAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyStepCounts { Schedules = 1, PrimaryOwners = 1, CoverageRows = 1 });

        (await _service.GetAsync(SurveyId)).Value.CanPublish.Should().BeTrue();
        (await _service.PublishAsync(SurveyId)).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(1, "complete")]
    [InlineData(2, "incomplete")]
    public async Task KaryakarReportOwners_NeedExactlyOnePrimary(int primaryOwners, string status)
    {
        _survey.SurveyAssignmentTypeId = KaryakarReport;
        _surveys.Setup(r => r.GetStepCountsAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyStepCounts { Schedules = 1, PrimaryOwners = primaryOwners, CoverageRows = 1 });

        (await StepAsync("owners")).Status.Should().Be(status);
        (await StepAsync("schedule")).Status.Should().Be("complete");
        (await StepAsync("coverage")).Status.Should().Be("complete");
    }

    [Fact]
    public async Task PublishAsync_Ready_ActivatesAfterLocking()
    {
        List<string> calls = [];
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);
        _templates.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("check")).ReturnsAsync(() => _stored);

        var result = await _service.PublishAsync(SurveyId);

        result.Value.Should().Be(SurveyId);
        calls.Should().Equal("lock", "check");
        _surveys.Verify(r => r.UpdateActiveAsync(It.Is<Survey>(s => s.IsActive), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PublishAsync_Blocked_IsAConflictWithTheBlockingIssuesOnly()
    {
        _survey.SurveyAssignmentTypeId = KaryakarReport;
        _stored.Clear();
        _survey.EnableMultiLanguage = true;

        var result = await _service.PublishAsync(SurveyId);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be(
            "The survey can't be published: The survey has no questions. Multi-language is on without a primary language. "
            + "The survey has no schedule. The survey needs exactly one primary owner. The survey has no coverage.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task PublishAsync_AlreadyPublishedWithIssues_SucceedsWithoutWriting()
    {
        _survey.IsActive = true;
        _stored.Clear();

        (await _service.PublishAsync(SurveyId)).IsSuccess.Should().BeTrue();

        VerifyNoWrite();
        (await _service.GetAsync(SurveyId)).Value.CanPublish.Should().BeFalse("progress still shows the issue");
    }

    [Fact]
    public async Task UnpublishAsync_Published_Deactivates_WithoutChecks()
    {
        _survey.IsActive = true;
        _stored.Clear();

        (await _service.UnpublishAsync(SurveyId)).IsSuccess.Should().BeTrue();

        _surveys.Verify(r => r.UpdateActiveAsync(It.Is<Survey>(s => !s.IsActive), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UnpublishAsync_NotPublished_SucceedsWithoutWriting()
    {
        (await _service.UnpublishAsync(SurveyId)).IsSuccess.Should().BeTrue();

        VerifyNoWrite();
    }

    [Fact]
    public async Task SurveyDeletedMeanwhile_IsNotFound()
    {
        _surveys.Setup(r => r.UpdateActiveAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.PublishAsync(SurveyId)).IsNotFound.Should().BeTrue();
        _survey.IsActive = true;
        (await _service.UnpublishAsync(SurveyId)).IsNotFound.Should().BeTrue();
    }

    private void AddEffect(int ruleId, string type, int questionId, int? responseId = null)
    {
        _storedEffects.Add(new SurveyFieldRuleEffect
        {
            SurveyFieldRuleEffectId = _storedEffects.Count + 1,
            SurveyFieldRuleId = ruleId,
            EffectType = type,
            QuestionId = questionId,
            ResponseId = responseId
        });
    }

    private void AddBranch(int ruleId, string type, int? sectionId)
    {
        _storedBranches.Add(new SurveyFieldRuleBranch
        {
            SurveyFieldRuleBranchId = _storedBranches.Count + 1,
            SurveyFieldRuleId = ruleId,
            BranchType = type,
            SectionId = sectionId
        });
    }

    private async Task AssertBlockedAsync(string key, params string[] issues)
    {
        var progress = (await _service.GetAsync(SurveyId)).Value;
        var step = progress.Steps.Single(s => s.Key == key);

        step.Status.Should().Be("incomplete");
        step.Issues.Should().Equal(issues);
        progress.CanPublish.Should().BeFalse();
        (await _service.PublishAsync(SurveyId)).IsConflict.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task SavedDesign_IsComplete_AndNeverBlocks()
    {
        _designs.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyDesign { SurveyDesignId = 1, SurveyId = SurveyId });

        var step = await StepAsync("design");

        (step.Applicable, step.BlocksPublishing, step.Status).Should().Be((true, false, "complete"));
        step.Issues.Should().BeEmpty();
    }

    private async Task<SurveyStepDto> StepAsync(string key)
    {
        return (await _service.GetAsync(SurveyId)).Value.Steps.Single(s => s.Key == key);
    }

    private void VerifyNoWrite()
    {
        _surveys.Verify(r => r.UpdateActiveAsync(It.IsAny<Survey>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void AddRule(int id, string name, bool active = true)
    {
        _storedRules.Add(new SurveyFieldRule { SurveyFieldRuleId = id, SurveyId = SurveyId, Name = name, IsActive = active });
    }

    private void AddCondition(int ruleId, int questionId, int? responseId = null)
    {
        _storedConditions.Add(new SurveyFieldRuleCondition
        {
            SurveyFieldRuleId = ruleId,
            QuestionId = questionId,
            ResponseId = responseId
        });
    }

    private void AddAction(int ruleId, int questionId)
    {
        _storedActions.Add(new SurveyFieldRuleAction { SurveyFieldRuleId = ruleId, QuestionId = questionId });
    }
}
