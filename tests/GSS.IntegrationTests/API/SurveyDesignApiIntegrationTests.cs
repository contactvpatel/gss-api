using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// A survey's design end to end on the real database: themes, saving and reading the design, locks, and cloning. ASM
/// permission and department scope are faked; everything else is the real pipeline.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyDesignApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private sealed record Seed(int SubType, int Assignment, int Anonymous, int English, int Gss, int Brand, int Other);

    [Fact]
    public async Task Design_IsListedSavedReadAndCloned()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string designUrl = $"/api/v1/surveys/{survey.SurveyId}/design";

        var unsaved = await GetAsync<SurveyDesignDto>(client, designUrl);
        (unsaved.IsSaved, unsaved.Theme.SurveyThemeId, unsaved.Theme.Name).Should().Be((false, (int?)null, "GSS default"));
        unsaved.Overrides.Should().BeEmpty();
        (await StepStatusAsync(client, survey.SurveyId)).Should().Be("optional");

        var themes = await GetAsync<IReadOnlyList<SurveyThemeDto>>(client, "/api/v1/survey-themes");
        themes.Select(t => t.SurveyThemeId).Should().Equal(null, seed.Gss, seed.Brand);
        themes[2].LockedPaths.Should().Equal("color.primary");
        themes[2].Tokens["color.primary"].GetString().Should().Be("#A33A3A");

        SaveSurveyDesignDto save = new()
        {
            SurveyThemeId = seed.Brand,
            Overrides = Tokens(("density", "\"compact\""), ("background.color", "\"#fbf1ee\""), ("font.family", "\"Ovo\"")),
            ThankYou = new SaveSurveyThankYouDto
            {
                Heading = "Thank you",
                Message = "Submitted.\nSee My reports.",
                Picture = "header",
                ShowClose = false
            }
        };
        await PutAsync(client, designUrl, save);
        await PutAsync(client, designUrl, save);

        // The Languages step sets the page's translations, and saving the design again keeps them.
        Dictionary<string, SurveyThankYouTranslationDto> gujarati = new() { ["gu"] = new() { Heading = "આભાર", Message = "સબમિટ થયું." } };
        await PutAsync(client, $"/api/v1/surveys/{survey.SurveyId}/languages", new UpdateSurveyLanguagesDto
        {
            EnableMultiLanguage = true,
            PrimaryLanguageId = seed.English,
            Translations = new Dictionary<string, SurveyTranslationDto> { ["gu"] = new() { Name = "નામ", Description = "વર્ણન" } },
            ThankYouTranslations = gujarati
        });
        await PutAsync(client, designUrl, save);
        (await GetAsync<SurveyLanguagesDto>(client, $"/api/v1/surveys/{survey.SurveyId}/languages"))
            .ThankYouTranslations.Should().BeEquivalentTo(gujarati);

        var saved = await GetAsync<SurveyDesignDto>(client, designUrl);
        (saved.IsSaved, saved.Theme.SurveyThemeId, saved.Theme.Version).Should().Be((true, seed.Brand, 2));
        saved.Overrides.Keys.Should().BeEquivalentTo("density", "background.color");
        saved.Overrides["background.color"].GetString().Should().Be("#FBF1EE");
        saved.ThankYou.Should().BeEquivalentTo(save.ThankYou);
        saved.ThankYou.Translations.Should().BeEquivalentTo(gujarati);
        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyDesign] WHERE [SurveyId] = {survey.SurveyId}")).Should().Be(1);
        (await ScalarAsync<string>($"SELECT [OverridesJson] FROM [dbo].[SurveyDesign] WHERE [SurveyId] = {survey.SurveyId}"))
            .Should().Be("""{"background.color":"#FBF1EE","density":"compact"}""");
        (await StepStatusAsync(client, survey.SurveyId)).Should().Be("complete");

        var clone = await PostAsync<SurveyDto>(
            client, $"/api/v1/surveys/{survey.SurveyId}/clone", "design-clone-1", new CloneSurveyDto { Name = "Copy" });
        var cloned = await GetAsync<SurveyDesignDto>(client, $"/api/v1/surveys/{clone.SurveyId}/design");
        JsonSerializer.Serialize(cloned).Should().Be(JsonSerializer.Serialize(saved));
    }

    [Fact]
    public async Task DesignHistory_HoldsEachChange_NewestFirst_AndStaysWithItsSurvey()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string designUrl = $"/api/v1/surveys/{survey.SurveyId}/design";
        SaveSurveyDesignDto first = new()
        {
            SurveyThemeId = seed.Brand,
            Overrides = Tokens(("density", "\"compact\"")),
            ThankYou = new SaveSurveyThankYouDto { Heading = "Thanks", Message = "First", Picture = "check", ShowClose = true }
        };
        var second = first with { SurveyThemeId = null, Overrides = Tokens(("choices", "\"chips\""), ("density", "\"spacious\"")) };

        (await GetAsync<IReadOnlyList<SurveyDesignVersionSummaryDto>>(client, $"{designUrl}/versions")).Should().BeEmpty();
        await PutAsync(client, designUrl, first);
        await PutAsync(client, designUrl, first);
        await PutAsync(client, designUrl, second);

        var versions = await GetAsync<IReadOnlyList<SurveyDesignVersionSummaryDto>>(client, $"{designUrl}/versions");
        versions.Select(v => (v.SurveyThemeId, v.ThemeName, v.Changes))
            .Should().Equal(((int?)null, (string?)null, 2), (seed.Brand, "Brand", 1));
        versions[0].SurveyDesignVersionId.Should().BeGreaterThan(versions[1].SurveyDesignVersionId);
        versions[0].Saved.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(5));

        var older = await GetAsync<SurveyDesignVersionDto>(client, $"{designUrl}/versions/{versions[1].SurveyDesignVersionId}");
        (older.Theme.SurveyThemeId, older.Theme.Name).Should().Be((seed.Brand, "Brand"));
        older.Overrides.Keys.Should().Equal("density");
        older.ThankYou.Should().Be(first.ThankYou);

        // Saving the older version again makes it the newest.
        await PutAsync(client, designUrl, first);
        (await GetAsync<IReadOnlyList<SurveyDesignVersionSummaryDto>>(client, $"{designUrl}/versions")).Should().HaveCount(3);

        var clone = await PostAsync<SurveyDto>(
            client, $"/api/v1/surveys/{survey.SurveyId}/clone", "history-clone-1", new CloneSurveyDto { Name = "Copy" });
        (await GetAsync<IReadOnlyList<SurveyDesignVersionSummaryDto>>(client, $"/api/v1/surveys/{clone.SurveyId}/design/versions"))
            .Should().BeEmpty();
        using var elsewhere = await client.GetAsync(
            $"/api/v1/surveys/{clone.SurveyId}/design/versions/{versions[1].SurveyDesignVersionId}");
        elsewhere.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Design_ThatBreaksARule_IsRejected_WritingNothing()
    {
        var seed = await ArrangeAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var survey = await CreateSurveyAsync(client, seed);
        string designUrl = $"/api/v1/surveys/{survey.SurveyId}/design";
        SaveSurveyDesignDto save = new()
        {
            SurveyThemeId = seed.Brand,
            Overrides = Tokens(),
            ThankYou = new SaveSurveyThankYouDto { Heading = "Thanks", Message = string.Empty, Picture = "check", ShowClose = true }
        };

        await ExpectAsync(client, designUrl, save with { Overrides = Tokens(("color.primary", "\"#1F5FBF\"")) },
            HttpStatusCode.Conflict, "color.primary");
        await ExpectAsync(client, designUrl, save with { SurveyThemeId = seed.Other }, HttpStatusCode.BadRequest, "another department");
        await ExpectAsync(client, designUrl, save with { Overrides = Tokens(("color.primary", "\"#FFFF00\"")) },
            HttpStatusCode.BadRequest, "too light");
        await ExpectAsync(client, designUrl, save with { Overrides = Tokens(("color.text", "\"#000000\"")) },
            HttpStatusCode.BadRequest, "not a design setting");

        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[SurveyDesign]")).Should().Be(0);
    }

    private static async Task ExpectAsync(
        HttpClient client, string url, SaveSurveyDesignDto body, HttpStatusCode status, string text)
    {
        using var response = await client.PutAsJsonAsync(url, body);
        string content = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, content);
        content.Should().Contain(text);
    }

    private static async Task<string> StepStatusAsync(HttpClient client, int surveyId)
    {
        var progress = await GetAsync<SurveyProgressDto>(client, $"/api/v1/surveys/{surveyId}/progress");
        return progress.Steps.Single(s => s.Key == "design").Status;
    }

    private static async Task PutAsync(HttpClient client, string url, object body)
    {
        using var response = await client.PutAsync(url, JsonContent.Create(body, body.GetType()));
        response.StatusCode.Should().Be(HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync());
    }

    private static Dictionary<string, JsonElement> Tokens(params (string Path, string Json)[] tokens)
    {
        return tokens.ToDictionary(t => t.Path, t => JsonDocument.Parse(t.Json).RootElement.Clone());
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
        int english = await InsertCodeAsync("PrimaryLanguageId", "English");
        int gss = await InsertThemeAsync("NULL", "Ocean", """{"color.primary":"#1F5FBF"}""", "[]");
        int brand = await InsertThemeAsync(
            Department.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "Brand",
            """{"color.primary":"#A33A3A","font.family":"Ovo"}""",
            """["color.primary"]""");
        int other = await InsertThemeAsync("31", "Other", "{}", "[]");
        return new Seed(subType, assignment, anonymous, english, gss, brand, other);
    }

    private static Task<int> InsertThemeAsync(string departmentId, string name, string tokens, string locks)
    {
        return InsertAsync($"""
            INSERT INTO [dbo].[SurveyTheme]
                ([DepartmentId], [Name], [TokensJson], [LockedPathsJson], [Version], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES ({departmentId}, N'{name}', N'{tokens}', N'{locks}', 2, 0, SYSUTCDATETIME(), 1, SYSUTCDATETIME(), 1)
            """);
    }

    private HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }

    private static Task<SurveyDto> CreateSurveyAsync(HttpClient client, Seed seed)
    {
        return PostAsync<SurveyDto>(client, "/api/v1/surveys", "design-1", new CreateSurveyDto
        {
            Name = "Sabha report",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = seed.SubType,
            SurveyAssignmentTypeId = seed.Assignment,
            SurveyAnonymousTypeId = seed.Anonymous
        });
    }
}
