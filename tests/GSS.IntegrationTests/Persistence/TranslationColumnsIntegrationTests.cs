using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// The legacy <c>LanguageMetadata</c> columns of <c>dbo.Section</c> and <c>dbo.RegularExpression</c> are written and read
/// back by single and batch writes, with Gujarati text intact.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class TranslationColumnsIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const string SectionJson = "{\"gu\":{\"Name\":\"સ્થળ\",\"Description\":\"\"}}";
    private const string MessageJson = "{\"gu\":{\"ValidationMessage\":\"ફક્ત અંકો\"}}";

    private async Task ResetAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
    }

    [Fact]
    public async Task Section_LanguageMetadata_IsWrittenAndRead()
    {
        await ResetAsync();
        var repository = fixture.CreateRepository<SectionRepository>();
        Section single = new() { Name = "Venue", DepartmentId = 30, LanguageMetadata = SectionJson };
        List<Section> batch = [new() { Name = "Batch", DepartmentId = 30, LanguageMetadata = SectionJson }];

        await repository.AddAsync(single);
        await repository.AddRangeAsync(batch);
        (await repository.GetByIdAsync(single.Id))!.LanguageMetadata.Should().Be(SectionJson);
        (await repository.GetByIdAsync(batch[0].Id))!.LanguageMetadata.Should().Be(SectionJson);

        single.LanguageMetadata = "{}";
        (await repository.UpdateAsync(single)).Should().BeTrue();
        (await repository.GetByIdAsync(single.Id))!.LanguageMetadata.Should().Be("{}");
    }

    [Fact]
    public async Task RegularExpression_LanguageMetadata_IsWrittenAndRead()
    {
        await ResetAsync();
        var repository = fixture.CreateRepository<RegularExpressionRepository>();
        RegularExpression single = new() { Name = "Digits", Pattern = "^[0-9]+$", ValidationMessage = "Digits only", LanguageMetadata = MessageJson };
        List<RegularExpression> batch = [new() { Name = "Batch", Pattern = "x", ValidationMessage = "m", LanguageMetadata = MessageJson }];

        await repository.AddAsync(single);
        await repository.AddRangeAsync(batch);
        (await repository.GetByIdAsync(single.Id))!.LanguageMetadata.Should().Be(MessageJson);
        (await repository.GetByIdAsync(batch[0].Id))!.LanguageMetadata.Should().Be(MessageJson);

        single.LanguageMetadata = null;
        (await repository.UpdateAsync(single)).Should().BeTrue();
        (await repository.GetByIdAsync(single.Id))!.LanguageMetadata.Should().BeNull();
    }
}
