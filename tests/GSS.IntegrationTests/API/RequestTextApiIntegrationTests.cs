using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.IntegrationTests.Fixtures;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.API;

/// <summary>
/// Request text end to end: every string arrives without surrounding whitespace, so it is stored and checked for
/// duplicates trimmed, and a translation's error names its language. ASM permission and department scope are faked.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class RequestTextApiIntegrationTests(WebAppFactory factory) : ApiIntegrationTestBase(factory)
{
    private const string Sections = "/api/v1/sections";

    [Fact]
    public async Task Text_IsStoredTrimmed_AndATrailingSpaceIsADuplicate()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);

        var created = await PostAsync<SectionDto>(client, Sections, "trimmed-section", new
        {
            name = "  Introduction \t",
            description = " About you ",
            departmentId = Department,
            translations = new Dictionary<string, object> { ["gu"] = new { name = " પરિચય ", description = "   " } }
        });

        (created.Name, created.Description).Should().Be(("Introduction", "About you"));
        created.Translations!["gu"].Should().Be(new SectionTranslationDto { Name = "પરિચય", Description = null });
        (await ScalarAsync<string>($"SELECT [Name] FROM [dbo].[Section] WHERE [SectionId] = {created.SectionId}"))
            .Should().Be("Introduction");

        using var duplicate = await SendAsync(client, HttpMethod.Post, Sections,
            $$"""{"name":" Introduction ","departmentId":{{Department}}}""");
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict, await duplicate.Content.ReadAsStringAsync());

        using var blank = await SendAsync(client, HttpMethod.Put, $"{Sections}/{created.SectionId}", """{"name":"   "}""");
        blank.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task TranslationErrors_NameTheirLanguage()
    {
        await ResetDatabaseAsync();
        using var host = CreateHost(Factory);
        using var client = CreateClient(host);

        using var response = await SendAsync(client, HttpMethod.Post, Sections,
            $$$$"""{"name":"Section","departmentId":{{{{Department}}}},"translations":{"gu":{"name":"  "},"hi":{"name":"x"}}}""");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("message").GetString())
            .Should().BeEquivalentTo(
                "Translations[gu].Name: Translation Name is required.",
                "Translations[hi]: Translations support only these languages: gu.");
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, string json)
    {
        using HttpRequestMessage request = new(method, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        return await client.SendAsync(request);
    }

    private HttpClient CreateClient(WebApplicationFactory<GSS.Api.Program> host)
    {
        var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = Client.DefaultRequestHeaders.Authorization;
        return client;
    }
}
