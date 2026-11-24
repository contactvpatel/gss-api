using Dapper;
using FluentAssertions;
using GSS.Core.Entities;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;

namespace GSS.IntegrationTests.Persistence;

/// <summary>
/// <see cref="SurveySubTypeRepository"/> on the real legacy <c>dbo.SurveySubType</c> table: its own identity column,
/// <c>IsDeleted</c> soft delete, and the department scoping through <c>dbo.SurveyType</c>.
/// </summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveySubTypeRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private const int DepartmentA = 30;
    private const int DepartmentB = 31;

    private async Task<(SurveySubTypeRepository Repository, int TypeA, int TypeB)> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int typeA = await InsertSurveyTypeAsync("Type A", DepartmentA);
        int typeB = await InsertSurveyTypeAsync("Type B", DepartmentB);
        return (fixture.CreateRepository<SurveySubTypeRepository>(), typeA, typeB);
    }

    [Fact]
    public async Task AddAsync_SetsTheIdentity_AndStampsTheAuditColumns()
    {
        var (repository, typeA, _) = await ArrangeAsync();
        SurveySubType entity = new() { SurveyTypeId = typeA, Name = "Pulse", Description = "Short" };

        await repository.AddAsync(entity);

        entity.SurveySubTypeId.Should().BePositive();
        var stored = await repository.GetByIdAsync(entity.SurveySubTypeId);
        stored.Should().NotBeNull();
        stored!.Name.Should().Be("Pulse");
        stored.IsDeleted.Should().BeFalse();
        stored.CreatedBy.Should().Be(int.Parse(TestUserContext.DefaultUserId));
        stored.LastUpdatedBy.Should().Be(stored.CreatedBy);
        stored.Created.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task UpdateAsync_ChangesTheRow_AndSoftDeletedRowsAreNotUpdatable()
    {
        var (repository, typeA, typeB) = await ArrangeAsync();
        SurveySubType entity = new() { SurveyTypeId = typeA, Name = "Pulse", Description = "Short" };
        await repository.AddAsync(entity);

        entity.Name = "Pulse 2";
        entity.SurveyTypeId = typeB;
        (await repository.UpdateAsync(entity)).Should().BeTrue();
        var stored = (await repository.GetByIdAsync(entity.Id))!;
        stored.Name.Should().Be("Pulse 2");
        stored.SurveyTypeId.Should().Be(typeB);

        await repository.DeleteAsync(entity);
        (await repository.GetByIdAsync(entity.Id)).Should().BeNull();
        (await repository.UpdateAsync(entity)).Should().BeFalse("a row deleted by a concurrent request is no longer updatable");
        (await repository.ExistsAsync(entity.Id, includeSoftDeleted: true)).Should().BeTrue();
        (await ScalarAsync<bool>($"SELECT IsDeleted FROM [dbo].[SurveySubType] WHERE SurveySubTypeId = {entity.Id}")).Should().BeTrue("the row stays in the table");
    }

    [Fact]
    public async Task BatchWrites_UseTheLegacyIdentityAndAuditColumns()
    {
        var (repository, typeA, _) = await ArrangeAsync();
        List<SurveySubType> entities =
        [
            new() { SurveyTypeId = typeA, Name = "One", Description = "a" },
            new() { SurveyTypeId = typeA, Name = "Two", Description = "b" }
        ];

        await repository.AddRangeAsync(entities);
        entities.Select(e => e.Id).Should().OnlyContain(id => id > 0).And.OnlyHaveUniqueItems();

        entities[0].Name = "One!";
        (await repository.UpdateRangeAsync(entities)).Should().BeTrue();
        (await repository.GetByIdAsync(entities[0].Id))!.Name.Should().Be("One!");

        await repository.DeleteRangeAsync(entities);
        (await repository.GetAllAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task GetByDepartmentsAsync_ReturnsOnlyActiveSubTypesOfTheDepartmentsSurveyTypes()
    {
        var (repository, typeA, typeB) = await ArrangeAsync();
        SurveySubType a1 = new() { SurveyTypeId = typeA, Name = "A1", Description = "d" };
        SurveySubType a2 = new() { SurveyTypeId = typeA, Name = "A2", Description = "d" };
        SurveySubType b1 = new() { SurveyTypeId = typeB, Name = "B1", Description = "d" };
        await repository.AddRangeAsync([a1, a2, b1]);
        await repository.DeleteAsync(a2);

        (await repository.GetByDepartmentsAsync([DepartmentA])).Select(s => s.Name).Should().Equal("A1");
        (await repository.GetByDepartmentsAsync([DepartmentA, DepartmentB])).Select(s => s.Name).Should().Equal("A1", "B1");
        (await repository.GetByDepartmentsAsync([DepartmentA, DepartmentB], typeB)).Select(s => s.Name).Should().Equal("B1");
        (await repository.GetByDepartmentsAsync([999])).Should().BeEmpty();
        (await repository.GetByDepartmentsAsync([])).Should().BeEmpty();
        (await repository.GetByDepartmentsAsync(Enumerable.Range(100, 12).Append(DepartmentB).ToArray()))
            .Select(s => s.Name).Should().BeEquivalentTo(["B1"], "a long department list is sent as one STRING_SPLIT parameter and still matches");
    }

    [Fact]
    public async Task NameExistsAsync_IsCaseInsensitive_PerSurveyType_IgnoresItselfAndDeletedRows()
    {
        var (repository, typeA, typeB) = await ArrangeAsync();
        SurveySubType pulse = new() { SurveyTypeId = typeA, Name = "Pulse", Description = "d" };
        SurveySubType gone = new() { SurveyTypeId = typeA, Name = "Gone", Description = "d" };
        await repository.AddRangeAsync([pulse, gone]);
        await repository.DeleteAsync(gone);

        (await repository.NameExistsAsync("pulse", typeA, 0)).Should().BeTrue("names compare case-insensitively");
        (await repository.NameExistsAsync("Pulse", typeA, pulse.Id)).Should().BeFalse("the sub-type being edited is not a duplicate of itself");
        (await repository.NameExistsAsync("Pulse", typeB, 0)).Should().BeFalse("names are unique per survey type");
        (await repository.NameExistsAsync("Gone", typeA, 0)).Should().BeFalse("deleted sub-types free their name");
    }

    [Fact]
    public async Task SurveyTypeAndDepartmentChecks_FollowTheOwningDepartment()
    {
        var (repository, typeA, typeB) = await ArrangeAsync();
        SurveySubType a1 = new() { SurveyTypeId = typeA, Name = "A1", Description = "d" };
        await repository.AddAsync(a1);
        await repository.DeleteAsync(a1);
        int deletedType = await InsertSurveyTypeAsync("Deleted", DepartmentA, isDeleted: true);

        (await repository.IsSurveyTypeInDepartmentsAsync(typeA, [DepartmentA])).Should().BeTrue();
        (await repository.IsSurveyTypeInDepartmentsAsync(typeB, [DepartmentA])).Should().BeFalse();
        (await repository.IsSurveyTypeInDepartmentsAsync(deletedType, [DepartmentA])).Should().BeFalse();
        (await repository.IsSurveyTypeInDepartmentsAsync(typeA, [])).Should().BeFalse();
        (await repository.IsInDepartmentsAsync(a1.Id, [DepartmentA])).Should().BeTrue("a deleted sub-type still belongs to its department, so deleting it twice stays a success");
        (await repository.IsInDepartmentsAsync(a1.Id, [DepartmentB])).Should().BeFalse();
        (await repository.FindActiveSurveyTypeIdsAsync([typeA, deletedType, 999])).Should().Equal(typeA);
    }

    [Fact]
    public async Task FindIdsWithActiveSurveysAsync_IgnoresDeletedSurveys()
    {
        var (repository, typeA, _) = await ArrangeAsync();
        SurveySubType used = new() { SurveyTypeId = typeA, Name = "Used", Description = "d" };
        SurveySubType onlyDeletedSurvey = new() { SurveyTypeId = typeA, Name = "Old", Description = "d" };
        SurveySubType unused = new() { SurveyTypeId = typeA, Name = "Unused", Description = "d" };
        await repository.AddRangeAsync([used, onlyDeletedSurvey, unused]);
        await InsertSurveyAsync(used.Id, isDeleted: false);
        await InsertSurveyAsync(used.Id, isDeleted: false);
        await InsertSurveyAsync(onlyDeletedSurvey.Id, isDeleted: true);

        (await repository.FindIdsWithActiveSurveysAsync([used.Id, onlyDeletedSurvey.Id, unused.Id])).Should().Equal(used.Id);
        (await repository.FindIdsWithActiveSurveysAsync([])).Should().BeEmpty();
    }

    private async Task<int> InsertSurveyTypeAsync(string name, int departmentId, bool isDeleted = false)
    {
        return await ScalarAsync<int>($@"
            INSERT INTO [dbo].[SurveyType] ([Name], [Description], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy])
            VALUES ('{name}', 'd', {departmentId}, {(isDeleted ? 1 : 0)}, 1, 1);
            SELECT CAST(SCOPE_IDENTITY() AS int)");
    }

    private async Task InsertSurveyAsync(int surveySubTypeId, bool isDeleted)
    {
        await ScalarAsync<int>($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {DepartmentA}, 1, 1, {(isDeleted ? 1 : 0)}, 1, 1, 1);
            SELECT 1");
    }

    private static async Task<T> ScalarAsync<T>(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-survey-sub-type-test"));
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql) ?? throw new InvalidOperationException("No value returned.");
    }
}
