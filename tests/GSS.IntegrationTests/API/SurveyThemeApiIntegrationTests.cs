using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GSS.Api.Models;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Department themes and design images end to end on the real database: upload and download, the theme library's
/// writes, and the rules that tie themes, images and surveys together. ASM permission and department scope are faked.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyThemeApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string Assets = "/api/v1/design-assets";
    private const string Themes = "/api/v1/survey-themes";

    [Fact]
    public async Task Image_IsUploadedOnce_AndDownloadedWithItsHashAsEntityTag()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);

        // Larger than the API's usual 1 MB body limit, which this endpoint raises to 2 MB.
        byte[] png = Png(1600, 400, length: 1_500_000);
        var first = await UploadAsync(client, Department, png, HttpStatusCode.Created);
        var again = await UploadAsync(client, Department, png, HttpStatusCode.Created);

        (first!.DesignAssetId, first.ContentType, first.Width, first.Height, first.ByteLength)
            .Should().Be((again!.DesignAssetId, "image/png", 1600, 400, png.Length));
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[DesignAsset]")).Should().Be(1);

        using var download = await client.GetAsync($"{Assets}/{first.DesignAssetId}");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        var cacheControl = download.Headers.CacheControl!;
        (cacheControl.Private, cacheControl.Public, cacheControl.NoStore, cacheControl.MaxAge).Should().Be((true, false, false, TimeSpan.FromDays(365)));
        cacheControl.Extensions.Should().ContainSingle(e => e.Name == "immutable");
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(png);

        using HttpRequestMessage revalidate = new(HttpMethod.Get, $"{Assets}/{first.DesignAssetId}");
        revalidate.Headers.IfNoneMatch.Add(download.Headers.ETag!);
        using var notModified = await client.SendAsync(revalidate);
        notModified.StatusCode.Should().Be(HttpStatusCode.NotModified);
    }

    [Fact]
    public async Task Image_ThatIsNotAnAcceptedImage_OrOfAnotherDepartment_IsRejected()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);

        await UploadAsync(client, Department, "<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray(), HttpStatusCode.BadRequest);
        await UploadAsync(client, Department, Png(4001, 10), HttpStatusCode.BadRequest);
        await UploadAsync(client, 31, Png(10, 10), HttpStatusCode.NotFound);

        int other = await InsertAsync("""
            INSERT INTO [dbo].[DesignAsset]
                ([DepartmentId], [ContentType], [Sha256], [ByteLength], [Width], [Height], [Content], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES (31, N'image/png', N'00', 1, 1, 1, 0x00, 0, SYSUTCDATETIME(), 1, SYSUTCDATETIME(), 1)
            """);
        using var unseen = await client.GetAsync($"{Assets}/{other}");
        unseen.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unseen.Headers.CacheControl!.NoStore.Should().BeTrue();
        (await ScalarAsync<int>("SELECT COUNT(*) FROM [dbo].[DesignAsset]")).Should().Be(1);
    }

    [Fact]
    public async Task DepartmentTheme_IsCreatedUsedChangedAndDeleted()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var banner = await UploadAsync(client, Department, Png(1600, 400), HttpStatusCode.Created);

        SaveSurveyThemeDto save = new()
        {
            DepartmentId = Department,
            Name = "Sabha",
            Tokens = Tokens(("color.primary", "\"#a33a3a\""), ("header.imageAssetId", banner!.DesignAssetId.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            LockedPaths = ["color.primary"]
        };
        var created = await PostAsync<SurveyThemeDto>(client, Themes, "theme-1", save);
        (created.Name, created.DepartmentId, created.Version, created.UsedBySurveys).Should().Be(("Sabha", (int?)Department, 1, (int?)0));
        created.Tokens.Should().HaveCount(Business.Helpers.SurveyThemeTokens.Rules.Count);
        created.Tokens["color.primary"].GetString().Should().Be("#A33A3A");

        await ExpectAsync(client, HttpMethod.Post, Themes, save, HttpStatusCode.Conflict, "already has a theme named 'Sabha'");
        await ExpectAsync(client, HttpMethod.Post, Themes, save with { Name = "Other", Tokens = Tokens(("header.logoAssetId", "999")) },
            HttpStatusCode.BadRequest, "Image 999 does not exist");
        await ExpectAsync(client, HttpMethod.Post, Themes, save with { DepartmentId = 31 }, HttpStatusCode.NotFound, "Department");

        int survey = await InsertSurveyAsync(client);
        await PutDesignAsync(client, survey, created.SurveyThemeId);
        var listed = await GetAsync<IReadOnlyList<SurveyThemeDto>>(client, Themes);
        listed.Single(t => t.SurveyThemeId == created.SurveyThemeId).UsedBySurveys.Should().Be(1);
        listed.Where(t => t.DepartmentId is null).Should().AllSatisfy(t => t.UsedBySurveys.Should().BeNull());

        string themeUrl = $"{Themes}/{created.SurveyThemeId}";
        await ExpectAsync(client, HttpMethod.Put, themeUrl, save with { Name = "Sabha 2", LockedPaths = [] }, HttpStatusCode.NoContent, string.Empty);
        var changed = await GetAsync<SurveyThemeDto>(client, themeUrl);
        (changed.Name, changed.Version, changed.LockedPaths.Count).Should().Be(("Sabha 2", 2, 0));

        await ExpectAsync(client, HttpMethod.Delete, themeUrl, null, HttpStatusCode.Conflict, "used by 1 survey");
        int gss = await InsertAsync("""
            INSERT INTO [dbo].[SurveyTheme]
                ([DepartmentId], [Name], [TokensJson], [LockedPathsJson], [Version], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES (NULL, N'Ocean', N'{}', N'[]', 1, 0, SYSUTCDATETIME(), 1, SYSUTCDATETIME(), 1)
            """);
        await ExpectAsync(client, HttpMethod.Put, $"{Themes}/{gss}", save, HttpStatusCode.Conflict, "GSS themes can't be changed");
        await ExpectAsync(client, HttpMethod.Delete, $"{Themes}/{gss}", null, HttpStatusCode.Conflict, "GSS themes can't be changed");

        await PutDesignAsync(client, survey, themeId: null);
        await ExpectAsync(client, HttpMethod.Delete, themeUrl, null, HttpStatusCode.NoContent, string.Empty);
        using var gone = await client.GetAsync(themeUrl);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SurveyDesign_MayShowOnlyItsDepartmentsImages()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);
        var banner = await UploadAsync(client, Department, Png(1600, 400), HttpStatusCode.Created);
        int survey = await InsertSurveyAsync(client);
        int other = await InsertAsync("""
            INSERT INTO [dbo].[DesignAsset]
                ([DepartmentId], [ContentType], [Sha256], [ByteLength], [Width], [Height], [Content], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy])
            VALUES (31, N'image/png', N'00', 1, 1, 1, 0x00, 0, SYSUTCDATETIME(), 1, SYSUTCDATETIME(), 1)
            """);

        await PutDesignAsync(client, survey, themeId: null, ("header.imageAssetId", $"{banner!.DesignAssetId}"));
        var design = await GetAsync<SurveyDesignDto>(client, $"/api/v1/surveys/{survey}/design");
        design.Overrides["header.imageAssetId"].GetInt32().Should().Be(banner.DesignAssetId);

        var render = await GetAsync<SurveyRenderDto>(client, $"/api/v1/surveys/{survey}/render");
        (render.SurveyId, render.Name).Should().Be((survey, "Sabha report"));
        render.Design.Overrides["header.imageAssetId"].GetInt32().Should().Be(banner.DesignAssetId);
        render.Questions.Should().BeEmpty();
        render.FieldRules.Should().BeEmpty();

        await ExpectAsync(client, HttpMethod.Put, $"/api/v1/surveys/{survey}/design", Design(null, ("header.logoAssetId", $"{other}")),
            HttpStatusCode.BadRequest, $"Image {other} does not exist in the department");
    }

    private static async Task<DesignAssetDto?> UploadAsync(HttpClient client, int departmentId, byte[] bytes, HttpStatusCode status)
    {
        using MultipartFormDataContent form = new();
        form.Add(new StringContent(departmentId.ToString(System.Globalization.CultureInfo.InvariantCulture)), "departmentId");
        ByteArrayContent file = new(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "banner.png");

        using var response = await client.PostAsync(Assets, form);
        response.StatusCode.Should().Be(status, await response.Content.ReadAsStringAsync());
        return status == HttpStatusCode.Created
            ? (await response.Content.ReadFromJsonAsync<Response<DesignAssetDto>>())!.Data
            : null;
    }

    private static async Task ExpectAsync(
        HttpClient client, HttpMethod method, string url, object? body, HttpStatusCode status, string text)
    {
        using HttpRequestMessage request = new(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        if (method == HttpMethod.Post)
        {
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        }

        using var response = await client.SendAsync(request);
        string content = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(status, content);
        if (text.Length > 0)
        {
            content.Should().Contain(text);
        }
    }

    private static Task PutDesignAsync(HttpClient client, int surveyId, int? themeId, params (string Path, string Json)[] overrides)
    {
        return ExpectAsync(
            client, HttpMethod.Put, $"/api/v1/surveys/{surveyId}/design", Design(themeId, overrides), HttpStatusCode.NoContent, string.Empty);
    }

    private static SaveSurveyDesignDto Design(int? themeId, params (string Path, string Json)[] overrides)
    {
        return new SaveSurveyDesignDto
        {
            SurveyThemeId = themeId,
            Overrides = Tokens(overrides),
            ThankYou = new SaveSurveyThankYouDto { Heading = "Thanks", Message = string.Empty, Picture = "check", ShowClose = true }
        };
    }

    private static Dictionary<string, JsonElement> Tokens(params (string Path, string Json)[] tokens)
    {
        return tokens.ToDictionary(t => t.Path, t => JsonDocument.Parse(t.Json).RootElement.Clone());
    }

    /// <summary>A PNG signature and header of the given size, padded to <paramref name="length"/> bytes.</summary>
    private static byte[] Png(int width, int height, int length = 64)
    {
        byte[] bytes = new byte[length];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13 }.CopyTo(bytes, 0);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        bytes[^1] = (byte)(width % 251);
        return bytes;
    }

    private static async Task<int> InsertSurveyAsync(HttpClient client)
    {
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        int assignment = await InsertCodeAsync("SurveyAssignmentTypeId", "Event");
        int anonymous = await InsertCodeAsync("SurveyAnonymousTypeId", "No");
        var survey = await PostAsync<SurveyDto>(client, "/api/v1/surveys", $"theme-survey-{Guid.NewGuid()}", new CreateSurveyDto
        {
            Name = "Sabha report",
            Description = "d",
            DepartmentId = Department,
            SurveySubTypeId = subType,
            SurveyAssignmentTypeId = assignment,
            SurveyAnonymousTypeId = anonymous
        });
        return survey.SurveyId;
    }

    private HttpClient CreateClient(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }
}
