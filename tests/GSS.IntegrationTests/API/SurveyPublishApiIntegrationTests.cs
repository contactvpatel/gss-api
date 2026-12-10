using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Field rules, languages and publishing end to end on the real database. ASM permission and department scope are
/// faked; everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyPublishApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int DropDown, int TextBox, int Response);

    [Fact]
    public async Task DraftSurvey_GetsRulesAndTranslations_ThenIsPublished()
    {
        var seed = await ArrangeAsync();
        int matchAll = await InsertCodeAsync("LogicalOperatorId", "Match All");
        int equal = await InsertCodeAsync("ComparisonOperatorId", "Equal");
        int show = await InsertCodeAsync("ActionId", "Show");
        int gujarati = await InsertCodeAsync("PrimaryLanguageId", "Gujarati");
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";

        using var empty = await client.PostAsync($"{surveyUrl}/publish", content: null);
        empty.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await empty.Content.ReadAsStringAsync()).Should().Contain("no questions");

        var questions = await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"{surveyUrl}/questions", "questions-1",
            new AddSurveyQuestionsDto { QuestionIds = [seed.DropDown, seed.TextBox] });

        SaveSurveyFieldRuleDto request = new()
        {
            Name = "Show the name",
            LogicalOperatorId = matchAll,
            Conditions =
            [
                new SurveyFieldRuleConditionInputDto
                {
                    QuestionId = seed.DropDown,
                    ComparisonOperatorId = equal,
                    ResponseId = seed.Response
                }
            ],
            Actions = [new SurveyFieldRuleActionInputDto { QuestionId = seed.TextBox, ActionId = show }]
        };
        var created = await PostAsync<SurveyFieldRuleDto>(client, $"{surveyUrl}/rules", "rule-1", request);
        created.Conditions.Single().ResponseName.Should().Be("Yes");

        var rules = await GetAsync<IReadOnlyList<SurveyFieldRuleDto>>(client, $"{surveyUrl}/rules");
        rules.Should().ContainSingle().Which.Should().BeEquivalentTo(created);
        rules[0].Actions.Single().QuestionName.Should().Be("Name");

        using var unchanged = await client.PutAsJsonAsync($"{surveyUrl}/rules/{created.SurveyFieldRuleId}", request with { Name = "Renamed" });
        unchanged.StatusCode.Should().Be(HttpStatusCode.NoContent, await unchanged.Content.ReadAsStringAsync());
        var renamed = (await GetAsync<IReadOnlyList<SurveyFieldRuleDto>>(client, $"{surveyUrl}/rules")).Single();
        renamed.Name.Should().Be("Renamed");
        renamed.Conditions.Single().SurveyFieldRuleConditionId.Should().Be(created.Conditions.Single().SurveyFieldRuleConditionId);
        renamed.Actions.Single().SurveyFieldRuleActionId.Should().Be(created.Actions.Single().SurveyFieldRuleActionId);

        int source = questions.Single(q => q.QuestionId == seed.DropDown).SurveyTemplateId;
        using var used = await client.DeleteAsync($"{surveyUrl}/questions/{source}");
        used.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var languages = await client.PutAsJsonAsync($"{surveyUrl}/languages", new UpdateSurveyLanguagesDto
        {
            EnableMultiLanguage = true,
            PrimaryLanguageId = gujarati,
            Translations = new Dictionary<string, SurveyTranslationDto>
            {
                ["gu"] = new() { Name = "ચાતુર્માસ", Description = "નિયમ" }
            }
        });
        languages.StatusCode.Should().Be(HttpStatusCode.NoContent, await languages.Content.ReadAsStringAsync());
        (await ScalarAsync<string>($"SELECT [LanguageMetadata] FROM [dbo].[Survey] WHERE [SurveyId] = {survey.SurveyId}"))
            .Should().Be("""{"gu":{"Name":"ચાતુર્માસ","Description":"નિયમ"}}""");
        (await GetAsync<SurveyLanguagesDto>(client, $"{surveyUrl}/languages")).Translations["gu"].Name.Should().Be("ચાતુર્માસ");

        (await GetAsync<SurveyProgressDto>(client, $"{surveyUrl}/progress")).CanPublish.Should().BeTrue();
        using var published = await client.PostAsync($"{surveyUrl}/publish", content: null);
        published.StatusCode.Should().Be(HttpStatusCode.NoContent, await published.Content.ReadAsStringAsync());
        (await GetAsync<SurveyDto>(client, surveyUrl)).IsActive.Should().BeTrue();

        using var renamedSurvey = await client.PutAsJsonAsync(surveyUrl, new UpdateSurveyDto { Name = "Pulse 2" });
        renamedSurvey.StatusCode.Should().Be(HttpStatusCode.NoContent, await renamedSurvey.Content.ReadAsStringAsync());
        (await GetAsync<SurveyDto>(client, surveyUrl)).IsActive.Should().BeTrue();

        using var deleted = await client.DeleteAsync($"{surveyUrl}/rules/{created.SurveyFieldRuleId}");
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        using var deletedAgain = await client.DeleteAsync($"{surveyUrl}/rules/{created.SurveyFieldRuleId}");
        deletedAgain.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetAsync<IReadOnlyList<SurveyFieldRuleDto>>(client, $"{surveyUrl}/rules")).Should().BeEmpty();

        using var unpublished = await client.PostAsync($"{surveyUrl}/unpublish", content: null);
        unpublished.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await GetAsync<SurveyDto>(client, surveyUrl)).IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Branches_AreSaved_Drawn_Kept_AndChecked()
    {
        var seed = await ArrangeAsync();
        int matchAll = await InsertCodeAsync("LogicalOperatorId", "Match All");
        int equal = await InsertCodeAsync("ComparisonOperatorId", "Equal");
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"{surveyUrl}/questions", "questions-1", new AddSurveyQuestionsDto { QuestionIds = [seed.DropDown, seed.TextBox] });
        int first = await InsertSectionAsync("First");
        int second = await InsertSectionAsync("Second");
        await ScalarAsync<int>($@"
            UPDATE [dbo].[SurveyTemplate] SET [SectionId] = {first}, [QuestionOrder] = 1 WHERE [SurveyId] = {survey.SurveyId} AND [QuestionId] = {seed.DropDown};
            UPDATE [dbo].[SurveyTemplate] SET [SectionId] = {second}, [QuestionOrder] = 2 WHERE [SurveyId] = {survey.SurveyId} AND [QuestionId] = {seed.TextBox};
            SELECT 1");
        SurveyFieldRuleConditionInputDto[] conditions =
            [new() { QuestionId = seed.DropDown, ComparisonOperatorId = equal, ResponseId = seed.Response }];
        SaveSurveyFieldRuleDto end = new()
        {
            Name = "Not attending",
            LogicalOperatorId = matchAll,
            Conditions = conditions,
            Branches =
            [
                new SurveyFieldRuleBranchInputDto
                {
                    Type = "EndSurvey",
                    Ending = new SurveyRuleEndingDto
                    {
                        Heading = "Thanks",
                        Message = "Nothing more to ask.",
                        Translations = new Dictionary<string, SurveyThankYouTranslationDto> { ["gu"] = new() { Heading = "આભાર", Message = "" } }
                    }
                }
            ]
        };

        var created = await PostAsync<SurveyFieldRuleDto>(client, $"{surveyUrl}/rules", "rule-end", end);
        created.Actions.Should().BeEmpty();
        created.Branches.Should().ContainSingle().Which.Ending!.Translations["gu"].Heading.Should().Be("આભાર");
        (await ScalarAsync<string>($"SELECT [EndingJson] FROM [dbo].[SurveyFieldRuleBranch] WHERE [SurveyFieldRuleId] = {created.SurveyFieldRuleId}"))
            .Should().Contain("આભાર");

        // A client that sends no branches keeps them.
        using var renamed = await client.PutAsJsonAsync(
            $"{surveyUrl}/rules/{created.SurveyFieldRuleId}",
            new { name = "Renamed", logicalOperatorId = matchAll, conditions, actions = new[] { new { questionId = seed.TextBox, actionId = await InsertCodeAsync("ActionId", "Show") } } });
        renamed.StatusCode.Should().Be(HttpStatusCode.NoContent, await renamed.Content.ReadAsStringAsync());

        var goTo = end with
        {
            Name = "Skip",
            Branches = [new SurveyFieldRuleBranchInputDto { Type = "GoToSection", SectionId = second }]
        };
        await PostAsync<SurveyFieldRuleDto>(client, $"{surveyUrl}/rules", "rule-goto", goTo);
        using var backwards = await client.PostAsJsonAsync(
            $"{surveyUrl}/rules", goTo with { Branches = [new SurveyFieldRuleBranchInputDto { Type = "GoToSection", SectionId = first }] });
        backwards.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await backwards.Content.ReadAsStringAsync()).Should().Contain("does not come after");

        var render = await GetAsync<SurveyRenderDto>(client, $"{surveyUrl}/render");
        render.FieldRules.Select(r => (r.Name, r.Actions.Count, r.Branches.Single().Type, r.Branches.Single().SectionName))
            .Should().Equal(("Renamed", 1, "EndSurvey", null), ("Skip", 0, "GoToSection", "Second"));
        (await GetAsync<SurveyProgressDto>(client, $"{surveyUrl}/progress")).CanPublish.Should().BeTrue();

        // The questions moved: the go-to now points back, which blocks publishing until the rule is fixed.
        await ScalarAsync<int>($"UPDATE [dbo].[SurveyTemplate] SET [QuestionOrder] = 0 WHERE [SurveyId] = {survey.SurveyId} AND [QuestionId] = {seed.TextBox}; SELECT 1");
        var progress = await GetAsync<SurveyProgressDto>(client, $"{surveyUrl}/progress");
        progress.CanPublish.Should().BeFalse();
        progress.Steps.Single(s => s.Key == "rules").Issues.Should().Equal("Rule 'Skip' goes to a section that does not come after its questions.");
    }

    [Fact]
    public async Task Effects_AreSaved_Drawn_Kept_AndChecked()
    {
        var seed = await ArrangeAsync();
        int matchAll = await InsertCodeAsync("LogicalOperatorId", "Match All");
        int equal = await InsertCodeAsync("ComparisonOperatorId", "Equal");
        int textBoxType = await InsertCodeAsync("QuestionTypeId", "Text Box");
        await ScalarAsync<int>($"UPDATE [dbo].[Question] SET [QuestionTypeId] = {textBoxType} WHERE [QuestionId] = {seed.TextBox}; SELECT 1");
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string surveyUrl = $"/api/v1/surveys/{survey.SurveyId}";
        await PostAsync<IReadOnlyList<SurveyQuestionDto>>(
            client, $"{surveyUrl}/questions", "questions-1", new AddSurveyQuestionsDto { QuestionIds = [seed.DropDown, seed.TextBox] });
        SurveyFieldRuleConditionInputDto[] conditions =
            [new() { QuestionId = seed.DropDown, ComparisonOperatorId = equal, ResponseId = seed.Response }];
        SaveSurveyFieldRuleDto rule = new()
        {
            Name = "Fill in",
            LogicalOperatorId = matchAll,
            Conditions = conditions,
            Effects =
            [
                new SurveyFieldRuleEffectInputDto { Type = "Require", QuestionId = seed.TextBox },
                new SurveyFieldRuleEffectInputDto { Type = "Disable", QuestionId = seed.TextBox },
                new SurveyFieldRuleEffectInputDto { Type = "SetValue", QuestionId = seed.TextBox, Value = "હા" }
            ]
        };

        var created = await PostAsync<SurveyFieldRuleDto>(client, $"{surveyUrl}/rules", "rule-effects", rule);
        created.Actions.Should().BeEmpty();
        created.Effects.Select(e => (e.Type, e.QuestionId, e.Value)).Should().Equal(
            ("Require", seed.TextBox, null), ("Disable", seed.TextBox, null), ("SetValue", seed.TextBox, "હા"));
        (await ScalarAsync<string>($"SELECT [Value] FROM [dbo].[SurveyFieldRuleEffect] WHERE [SurveyFieldRuleId] = {created.SurveyFieldRuleId} AND [EffectType] = 'SetValue'"))
            .Should().Be("હા");

        // A client that sends no effects keeps them.
        using var renamed = await client.PutAsJsonAsync(
            $"{surveyUrl}/rules/{created.SurveyFieldRuleId}",
            new { name = "Renamed", logicalOperatorId = matchAll, conditions, actions = new[] { new { questionId = seed.TextBox, actionId = await InsertCodeAsync("ActionId", "Show") } } });
        renamed.StatusCode.Should().Be(HttpStatusCode.NoContent, await renamed.Content.ReadAsStringAsync());

        using var conflicting = await client.PostAsJsonAsync($"{surveyUrl}/rules", rule with
        {
            Effects = [new SurveyFieldRuleEffectInputDto { Type = "SetValue", QuestionId = seed.DropDown, ResponseId = seed.Response }]
        });
        conflicting.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await conflicting.Content.ReadAsStringAsync()).Should().Contain("both a condition and an action");

        var render = await GetAsync<SurveyRenderDto>(client, $"{surveyUrl}/render");
        render.FieldRules.Single().Effects.Select(e => e.Type).Should().Equal("Require", "Disable", "SetValue");
        (await GetAsync<SurveyProgressDto>(client, $"{surveyUrl}/progress")).CanPublish.Should().BeTrue();
    }

    private static Task<int> InsertSectionAsync(string name)
    {
        return InsertAsync(
            $"INSERT INTO [dbo].[Section] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'{name}', {Department}, 0, 1, 1)");
    }

    [Theory]
    [InlineData("POST", "rules", """{"name":"r","logicalOperatorId":1,"conditions":[null],"actions":[{"questionId":1,"actionId":1}]}""")]
    [InlineData("POST", "rules", """{"name":"r","logicalOperatorId":1,"conditions":[{"questionId":1,"comparisonOperatorId":1}],"actions":null}""")]
    [InlineData("PUT", "rules/1", """{"name":null,"logicalOperatorId":1,"conditions":null,"actions":[null]}""")]
    [InlineData("PUT", "languages", """{"enableMultiLanguage":true,"primaryLanguageId":1,"translations":{"gu":null}}""")]
    [InlineData("PUT", "languages", """{}""")]
    public async Task MalformedBodies_Are400(string method, string path, string body)
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        using HttpRequestMessage request = new(new HttpMethod(method), $"/api/v1/surveys/{survey.SurveyId}/{path}")
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };

        using var response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest, await response.Content.ReadAsStringAsync());
    }

    private async Task<Seed> ArrangeAsync()
    {
        await ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Event");
        int anonymous = await InsertCodeAsync("SurveyAnonymousTypeId", "No");
        int dropDownType = await InsertCodeAsync("QuestionTypeId", "Drop Down");
        int dropDown = await InsertQuestionAsync("Attending", dropDownType);
        int textBox = await InsertQuestionAsync("Name", dropDownType + 999);
        int response = await InsertAsync(
            $"INSERT INTO [dbo].[Response] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES (N'Yes', {Department}, 0, 1, 1)");
        await InsertAsync(
            $"INSERT INTO [dbo].[QuestionResponse] ([QuestionId], [ResponseId], [DisplayOrder], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({dropDown}, {response}, 1, 0, 1, 1)");
        return new Seed(subType, assignment, anonymous, dropDown, textBox, response);
    }

    private HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static Task<SurveyDto> CreateSurveyAsync(HttpClient client, Seed seed)
    {
        return PostAsync<SurveyDto>(client, "/api/v1/surveys", "survey-1", new CreateSurveyDto
        {
            Name = "Pulse",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = seed.SubType,
            SurveyAssignmentTypeId = seed.Assignment,
            SurveyAnonymousTypeId = seed.Anonymous
        });
    }
}
