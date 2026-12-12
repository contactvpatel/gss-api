using FluentAssertions;
using GSS.Core.Entities;
using GSS.Core.Models;
using GSS.Infrastructure.Repositories;
using GSS.IntegrationTests.Fixtures;
using Microsoft.Data.SqlClient;
using Xunit;
using static GSS.IntegrationTests.Fixtures.SurveyApi;

namespace GSS.IntegrationTests.Persistence;

/// <summary>Share links, the response lookups they need and the single-use public launch, on the real database.</summary>
[Collection("IntegrationDatabase")]
[Trait("Category", TestCategories.Integration)]
public class SurveyShareLinkRepositoryIntegrationTests(TestDatabaseFixture fixture, WebAppFactory factory)
{
    private static readonly DateTime Now = new(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);

    private sealed record Seed(
        SurveyShareLinkRepository Links, SurveyResponseRepository Responses, SurveyLaunchRepository Launches, int Survey, int OtherSurvey);

    [Fact]
    public async Task Add_RoundTripsEveryColumn_AndFindsTheLinkByHashAndApplicationId()
    {
        var seed = await ArrangeAsync();
        var link = NewLink(seed.Survey, ShareLinkAccessModes.Public, 1);
        link.OpensAt = Now;
        link.ClosesAt = Now.AddDays(3);
        link.MaxResponses = 50;

        var added = await seed.Links.AddAsync(link);

        added.SurveyShareLinkId.Should().BePositive();
        foreach (var found in new[]
        {
            await seed.Links.GetByTokenHashAsync(link.TokenHash),
            await seed.Links.GetByApplicationIdAsync(link.ApplicationId),
            await seed.Links.GetByIdAsync(added.SurveyShareLinkId)
        })
        {
            found.Should().NotBeNull();
            found!.SurveyId.Should().Be(seed.Survey);
            found.ApplicationId.Should().Be(link.ApplicationId);
            found.TokenHash.Should().Equal(link.TokenHash);
            found.TokenCipher.Should().Equal(link.TokenCipher);
            found.TokenKeyVersion.Should().Be(1);
            found.AccessMode.Should().Be(ShareLinkAccessModes.Public);
            found.Label.Should().Be("Hall poster");
            found.OpensAt.Should().Be(Now);
            found.ClosesAt.Should().Be(Now.AddDays(3));
            found.MaxResponses.Should().Be(50);
            found.IsActive.Should().BeTrue();
            found.IsDeleted.Should().BeFalse();
        }

        (await seed.Links.GetByTokenHashAsync(Hash(250))).Should().BeNull();
        (await seed.Links.GetByApplicationIdAsync(Guid.NewGuid())).Should().BeNull();
    }

    [Fact]
    public async Task Update_ChangesOnlyTheEditableColumns()
    {
        var seed = await ArrangeAsync();
        var link = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        link.Label = "Renamed";
        link.ClosesAt = Now.AddDays(1);
        link.MaxResponses = 5;
        link.IsActive = false;
        link.TokenHash = Hash(99);
        link.AccessMode = ShareLinkAccessModes.Public;

        (await seed.Links.UpdateAsync(link)).Should().BeTrue();

        var stored = (await seed.Links.GetByIdAsync(link.SurveyShareLinkId))!;
        stored.Label.Should().Be("Renamed");
        stored.ClosesAt.Should().Be(Now.AddDays(1));
        stored.MaxResponses.Should().Be(5);
        stored.IsActive.Should().BeFalse();
        stored.AccessMode.Should().Be(ShareLinkAccessModes.Sso);
        stored.TokenHash.Should().NotEqual(Hash(99));
    }

    [Fact]
    public async Task UpdateTokenCipher_ChangesOnlyTheCipherAndKeyVersion()
    {
        var seed = await ArrangeAsync();
        var link = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        byte[] cipher = Enumerable.Range(0, 44).Select(i => (byte)(i + 7)).ToArray();

        (await seed.Links.UpdateTokenCipherAsync(link.SurveyShareLinkId, 1, cipher, 2)).Should().BeTrue();

        var stored = (await seed.Links.GetByIdAsync(link.SurveyShareLinkId))!;
        stored.TokenCipher.Should().Equal(cipher);
        stored.TokenKeyVersion.Should().Be(2);
        stored.TokenHash.Should().Equal(link.TokenHash);
        stored.Label.Should().Be(link.Label);
        stored.ApplicationId.Should().Be(link.ApplicationId);
    }

    [Fact]
    public async Task UpdateTokenCipher_RowAlreadyOnAnotherKeyVersion_WritesNothingAndReturnsFalse()
    {
        var seed = await ArrangeAsync();
        var link = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 2));
        byte[] original = (await seed.Links.GetByIdAsync(link.SurveyShareLinkId))!.TokenCipher;

        // Another pod already rotated the row to version 2: this writer, still reading it as version 1, loses.
        (await seed.Links.UpdateTokenCipherAsync(link.SurveyShareLinkId, 1, new byte[44], 3)).Should().BeFalse();

        var stored = (await seed.Links.GetByIdAsync(link.SurveyShareLinkId))!;
        stored.TokenKeyVersion.Should().Be(2);
        stored.TokenCipher.Should().Equal(original);
    }

    [Fact]
    public async Task UpdateTokenCipher_DeletedOrMissingRow_ReturnsFalse()
    {
        var seed = await ArrangeAsync();
        var link = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        await seed.Links.DeleteAsync(link);

        (await seed.Links.UpdateTokenCipherAsync(link.SurveyShareLinkId, 1, new byte[44], 1)).Should().BeFalse();
        (await seed.Links.UpdateTokenCipherAsync(int.MaxValue, 1, new byte[44], 1)).Should().BeFalse();
    }

    [Fact]
    public async Task TokenHash_AndApplicationId_AreUnique()
    {
        var seed = await ArrangeAsync();
        var first = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));

        var sameHash = NewLink(seed.OtherSurvey, ShareLinkAccessModes.Sso, 1);
        sameHash.TokenHash = first.TokenHash;
        var sameApplication = NewLink(seed.OtherSurvey, ShareLinkAccessModes.Sso, 1);
        sameApplication.ApplicationId = first.ApplicationId;

        (await Assert.ThrowsAsync<SqlException>(() => seed.Links.AddAsync(sameHash))).Number.Should().BeOneOf(2601, 2627);
        (await Assert.ThrowsAsync<SqlException>(() => seed.Links.AddAsync(sameApplication))).Number.Should().BeOneOf(2601, 2627);
    }

    [Fact]
    public async Task GetBySurvey_ListsActiveRowsOldestFirst_AndSsoApplicationIdsOfEverySignedInLinkEvenDeleted()
    {
        var seed = await ArrangeAsync();
        var sso = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        var pub = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Public, 1));
        var revoked = NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1);
        revoked.IsActive = false;
        revoked = await seed.Links.AddAsync(revoked);
        var deleted = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        await seed.Links.DeleteAsync(deleted);
        await seed.Links.AddAsync(NewLink(seed.OtherSurvey, ShareLinkAccessModes.Sso, 1));

        (await seed.Links.GetBySurveyAsync(seed.Survey)).Select(l => l.SurveyShareLinkId)
            .Should().Equal(sso.SurveyShareLinkId, pub.SurveyShareLinkId, revoked.SurveyShareLinkId);
        (await seed.Links.GetSsoApplicationIdsAsync(seed.Survey))
            .Should().Equal(sso.ApplicationId, revoked.ApplicationId, deleted.ApplicationId);
        (await seed.Links.GetByTokenHashAsync(deleted.TokenHash)).Should().BeNull();
    }

    [Fact]
    public async Task GetNeedingRotation_ReturnsLinksOfOlderKeyVersions_UpToTheLimit()
    {
        var seed = await ArrangeAsync();
        var current = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 2));
        var old1 = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        var old2 = await seed.Links.AddAsync(NewLink(seed.OtherSurvey, ShareLinkAccessModes.Public, 1));
        var gone = await seed.Links.AddAsync(NewLink(seed.Survey, ShareLinkAccessModes.Sso, 1));
        await seed.Links.DeleteAsync(gone);

        (await seed.Links.GetNeedingRotationAsync(2, 10)).Select(l => l.SurveyShareLinkId)
            .Should().Equal(old1.SurveyShareLinkId, old2.SurveyShareLinkId);
        (await seed.Links.GetNeedingRotationAsync(2, 1)).Should().ContainSingle().Which.SurveyShareLinkId.Should().Be(old1.SurveyShareLinkId);
        // A row on a newer version than the caller's current is not older, so it is not selected.
        (await seed.Links.GetNeedingRotationAsync(1, 10)).Should().BeEmpty();
        (await seed.Links.GetNeedingRotationAsync(3, 10)).Select(l => l.SurveyShareLinkId)
            .Should().Equal(current.SurveyShareLinkId, old1.SurveyShareLinkId, old2.SurveyShareLinkId);
    }

    [Fact]
    public async Task FindLinkResponse_FindsAnAnonymousResponse_ByCreatedBy()
    {
        var seed = await ArrangeAsync();
        var link = Guid.NewGuid();
        int response = await InsertResponseAsync(seed.Survey, link, createdBy: 7001, personId: null);

        var found = await seed.Responses.FindLinkResponseAsync(seed.Survey, [link], 7001);

        found.Should().NotBeNull();
        found!.SurveyResponseId.Should().Be(response);
        found.PersonId.Should().BeNull();
        found.CreatedBy.Should().Be(7001);
        found.ApplicationId.Should().Be(link);
    }

    [Fact]
    public async Task FindLinkResponse_IgnoresPublicHostDeletedOtherPersonAndOtherSurveyRows()
    {
        var seed = await ArrangeAsync();
        var link = Guid.NewGuid();
        var hostApplication = Guid.NewGuid();
        await InsertResponseAsync(seed.Survey, link, createdBy: 0); // a public response: CreatedBy 0
        await InsertResponseAsync(seed.Survey, hostApplication, createdBy: 7001); // another application's row
        await InsertResponseAsync(seed.Survey, link, createdBy: 7001, deleted: true);
        await InsertResponseAsync(seed.Survey, link, createdBy: 7002);
        await InsertResponseAsync(seed.OtherSurvey, link, createdBy: 7001);

        (await seed.Responses.FindLinkResponseAsync(seed.Survey, [link], 7001)).Should().BeNull();
        (await seed.Responses.FindLinkResponseAsync(seed.Survey, [], 7001)).Should().BeNull();
    }

    [Fact]
    public async Task FindLinkResponse_FindsViaTheSecondLinkOfTheSameSurvey_AndPrefersTheLowestId()
    {
        var seed = await ArrangeAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        int viaSecond = await InsertResponseAsync(seed.Survey, second, createdBy: 7001);
        await InsertResponseAsync(seed.Survey, first, createdBy: 7001);

        var found = await seed.Responses.FindLinkResponseAsync(seed.Survey, [first, second], 7001);

        found!.SurveyResponseId.Should().Be(viaSecond);
        (await seed.Responses.FindLinkResponseAsync(seed.Survey, [first], 7001))!.SurveyResponseId.Should().NotBe(viaSecond);
    }

    [Fact]
    public async Task CountByApplicationIds_CountsEachActiveRowOnce_AndOmitsLinksWithoutResponses()
    {
        var seed = await ArrangeAsync();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var empty = Guid.NewGuid();
        await InsertResponseAsync(seed.Survey, a);
        await InsertResponseAsync(seed.Survey, a, createdBy: 7001);
        await InsertResponseAsync(seed.Survey, a, deleted: true);
        await InsertResponseAsync(seed.Survey, b);
        await InsertResponseAsync(seed.OtherSurvey, b);

        var counts = await seed.Responses.CountByApplicationIdsAsync(seed.Survey, [a, b, empty]);

        counts.Should().BeEquivalentTo(new Dictionary<Guid, int> { [a] = 2, [b] = 1 });
        (await seed.Responses.CountByApplicationIdsAsync(seed.Survey, [])).Should().BeEmpty();
    }

    [Fact]
    public async Task TryConsume_SucceedsOnceOnly_AndStoresWhen()
    {
        var seed = await ArrangeAsync();
        var launch = await seed.Launches.AddAsync(NewLaunch(seed.Survey, SurveyLaunchSources.PublicLink));

        (await seed.Launches.TryConsumeAsync(launch.LaunchKey, Now)).Should().BeTrue();
        (await seed.Launches.TryConsumeAsync(launch.LaunchKey, Now.AddMinutes(1))).Should().BeFalse();
        (await seed.Launches.TryConsumeAsync(Guid.NewGuid(), Now)).Should().BeFalse();

        var stored = await seed.Launches.GetActiveAsync(launch.LaunchKey, Now);
        stored!.ConsumedAt.Should().Be(Now);
        stored.Source.Should().Be(SurveyLaunchSources.PublicLink);
    }

    /// <summary>Only a public launch that has not run out can be used: the save's own read is not the only guard.</summary>
    [Theory]
    [InlineData(SurveyLaunchSources.SsoLink, 30)]
    [InlineData(SurveyLaunchSources.LegacyUrl, 30)]
    [InlineData(SurveyLaunchSources.HostApi, 30)]
    [InlineData(SurveyLaunchSources.PublicLink, 0)]
    [InlineData(SurveyLaunchSources.PublicLink, -1)]
    public async Task TryConsume_OtherSourcesAndRunOutLaunches_AreNeverConsumed(string source, int minutesLeft)
    {
        var seed = await ArrangeAsync();
        var launch = NewLaunch(seed.Survey, source);
        launch.ExpiresAt = Now.AddMinutes(minutesLeft);
        await seed.Launches.AddAsync(launch);

        (await seed.Launches.TryConsumeAsync(launch.LaunchKey, Now)).Should().BeFalse();

        (await ScalarAsync<int>($"SELECT COUNT(*) FROM [dbo].[SurveyLaunch] WHERE [LaunchKey] = '{launch.LaunchKey}' AND [ConsumedAt] IS NULL"))
            .Should().Be(1);
    }

    [Fact]
    public async Task TryConsume_RacingCallers_HaveExactlyOneWinner()
    {
        var seed = await ArrangeAsync();
        var launch = await seed.Launches.AddAsync(NewLaunch(seed.Survey, SurveyLaunchSources.PublicLink));

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            fixture.CreateRepository<SurveyLaunchRepository>().TryConsumeAsync(launch.LaunchKey, Now)));

        results.Count(r => r).Should().Be(1);
    }

    [Theory]
    [InlineData(SurveyLaunchSources.PublicLink)]
    [InlineData(SurveyLaunchSources.SsoLink)]
    [InlineData(SurveyLaunchSources.LegacyUrl)]
    [InlineData(SurveyLaunchSources.HostApi)]
    public async Task Launch_AcceptsEverySource(string source)
    {
        var seed = await ArrangeAsync();

        var launch = await seed.Launches.AddAsync(NewLaunch(seed.Survey, source));

        (await seed.Launches.GetActiveAsync(launch.LaunchKey, Now))!.Source.Should().Be(source);
    }

    [Fact]
    public async Task Launch_RejectsAnUnknownSource()
    {
        var seed = await ArrangeAsync();

        (await Assert.ThrowsAsync<SqlException>(() => seed.Launches.AddAsync(NewLaunch(seed.Survey, "Nope")))).Number.Should().Be(547);
    }

    [Fact]
    public async Task ResponseIndex_ExistsOnSurveyApplicationAndCreatedBy_FilteredToActiveRows()
    {
        _ = await ArrangeAsync();

        string? filter = await ScalarNullableAsync(@"SELECT i.[filter_definition] FROM sys.indexes AS i
            WHERE i.[name] = N'IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy' AND i.[object_id] = OBJECT_ID(N'[dbo].[SurveyResponse]')");
        filter.Should().Be("([IsDeleted]=(0))");
        (await ScalarAsync<string>(@"SELECT STRING_AGG(c.[name], N',') WITHIN GROUP (ORDER BY ic.[key_ordinal])
            FROM sys.indexes AS i JOIN sys.index_columns AS ic ON ic.[object_id] = i.[object_id] AND ic.[index_id] = i.[index_id]
            JOIN sys.columns AS c ON c.[object_id] = ic.[object_id] AND c.[column_id] = ic.[column_id]
            WHERE i.[name] = N'IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy' AND i.[object_id] = OBJECT_ID(N'[dbo].[SurveyResponse]')"))
            .Should().Be("SurveyId,ApplicationId,CreatedBy");
    }

    private static async Task<string?> ScalarNullableAsync(string sql)
    {
        await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString("gss-survey-api-test"));
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        return await command.ExecuteScalarAsync() as string;
    }

    private static byte[] Hash(byte seed) => Enumerable.Repeat(seed, 32).ToArray();

    private static SurveyShareLink NewLink(int surveyId, string mode, byte keyVersion)
    {
        return new SurveyShareLink
        {
            SurveyId = surveyId,
            ApplicationId = Guid.NewGuid(),
            TokenHash = Guid.NewGuid().ToByteArray().Concat(Guid.NewGuid().ToByteArray()).ToArray(),
            TokenCipher = Enumerable.Repeat((byte)7, 44).ToArray(),
            TokenKeyVersion = keyVersion,
            AccessMode = mode,
            Label = "Hall poster",
            IsActive = true
        };
    }

    private static SurveyLaunchRecord NewLaunch(int surveyId, string source)
    {
        return new SurveyLaunchRecord
        {
            LaunchKey = Guid.NewGuid(),
            Source = source,
            SurveyId = surveyId,
            ApplicationId = Guid.NewGuid(),
            UserId = 0,
            Mode = SurveyLaunchModes.Respond,
            Created = Now,
            ExpiresAt = Now.AddMinutes(30)
        };
    }

    private static Task<int> InsertResponseAsync(int surveyId, Guid applicationId, bool deleted = false, int createdBy = 0, int? personId = null)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[SurveyResponse]
                ([SurveyId], [IsDeleted], [Created], [CreatedBy], [LastUpdated], [LastUpdatedBy], [ApplicationId], [PersonId])
            VALUES ({surveyId}, {(deleted ? 1 : 0)}, '2026-12-11T09:00:00', {createdBy}, '2026-12-11T09:00:00', {createdBy},
                '{applicationId}', {(personId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "NULL")})");
    }

    private async Task<Seed> ArrangeAsync()
    {
        _ = factory.Server; // startup migrations create the schema in a brand-new test database
        await fixture.ResetDatabaseAsync();
        int surveyType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveyType] ([Name], [DepartmentId], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ('t', {Department}, 0, 1, 1)");
        int subType = await InsertAsync(
            $"INSERT INTO [dbo].[SurveySubType] ([SurveyTypeId], [Name], [IsDeleted], [CreatedBy], [LastUpdatedBy]) VALUES ({surveyType}, 's', 0, 1, 1)");
        return new Seed(
            fixture.CreateRepository<SurveyShareLinkRepository>(),
            fixture.CreateRepository<SurveyResponseRepository>(),
            fixture.CreateRepository<SurveyLaunchRepository>(),
            await InsertSurveyAsync(subType),
            await InsertSurveyAsync(subType));
    }

    private static Task<int> InsertSurveyAsync(int surveySubTypeId)
    {
        return InsertAsync($@"
            INSERT INTO [dbo].[Survey]
                ([Name], [Description], [SurveySubTypeId], [DepartmentId], [SurveyAssignmentTypeId], [IsActive], [IsDeleted], [CreatedBy], [LastUpdatedBy], [SurveyAnonymousTypeId])
            VALUES ('s', 'd', {surveySubTypeId}, {Department}, 1, 1, 0, 1, 1, 1)");
    }
}
