using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>
/// The old survey URLs are read as the old MVC page read them, and ERS's encryption is read byte for byte.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class LegacySurveyQueryTests
{
    private const string Key = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=";

    [Fact]
    public void Plain_EmsLink_IsBound_LikeMvc()
    {
        var context = LegacySurveyQuery.ParsePlain(
            "?eid=5531&pid=3321&uid=104233&ENTITYID=77&gid=4&did=9&rid=18&surveyResponseId=12&surveyOccurrenceId=&theme=EMS");

        context.EventId.Should().Be(5531);
        context.PositionId.Should().Be(3321);
        context.UserId.Should().Be(104233);
        context.EntityId.Should().Be(77, "keys are case-insensitive, as in MVC binding");
        context.GeoLevelId.Should().Be(4);
        context.DepartmentId.Should().Be(9);
        context.RoleId.Should().Be(18);
        context.SurveyOccurrenceId.Should().BeNull("a blank number is missing");
        context.Theme.Should().Be("EMS");
        context.IsViewOnly.Should().BeFalse();
        context.ApplicationId.Should().BeNull();
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("uid=", 0)]
    [InlineData("uid=abc", 0)]
    [InlineData("uid=42&uid=43", 42)]
    public void Plain_MissingOrBadUid_IsZero_AndTheFirstValueWins(string query, int expected)
    {
        LegacySurveyQuery.ParsePlain(query).UserId.Should().Be(expected);
    }

    [Fact]
    public void Plain_FamilyInfo_IsUrlDecoded_AndViewOnlyIsRead()
    {
        var context = LegacySurveyQuery.ParsePlain("familyinfo=%7B%22First_Name%22%3A%22Asha%22%7D&isViewOnlyMode=True");

        context.FamilyInfo.Should().Be("""{"First_Name":"Asha"}""");
        context.IsViewOnly.Should().BeTrue();
    }

    [Fact]
    public void Encrypted_ErsLink_ProducedByErsCode_IsReadAndLowerCased()
    {
        string query = "eid=901&pid=&uid=208811&entityid=&gid=&did=&rid=&surveyResponseId=&surveyOccurrenceId=44&prid=208812&peid=1402"
            + "&aid=BAB84BB7-FAB3-4A1C-B6FD-7125C9E63500&familyinfo={\"First_Name\":\"Asha\"}";
        string cipher = ErsEncrypt(query, Key);

        var context = LegacySurveyQuery.ParseEncrypted(cipher, Key);

        context.Should().NotBeNull();
        context!.EventId.Should().Be(901);
        context.UserId.Should().Be(208811);
        context.PersonId.Should().Be(208812);
        context.PersonEntityId.Should().Be(1402);
        context.SurveyOccurrenceId.Should().Be(44, "keys are matched case-insensitively after lower-casing");
        context.ApplicationId.Should().Be("bab84bb7-fab3-4a1c-b6fd-7125c9e63500");
        context.FamilyInfo.Should().Be("""{"first_name":"asha"}""", "the old page lower-cased the whole decrypted query");
    }

    [Fact]
    public void Encrypted_PercentEncodedCipher_IsReadToo()
    {
        string cipher = LegacySurveyQuery.Encrypt("uid=7&eid=8", Key);

        LegacySurveyQuery.ParseEncrypted(Uri.EscapeDataString(cipher), Key)!.EventId.Should().Be(8);
    }

    [Theory]
    [InlineData("not base64 at all")]
    [InlineData("AAAA")]
    [InlineData("")]
    public void Encrypted_Garbage_IsNull(string cipher)
    {
        LegacySurveyQuery.ParseEncrypted(cipher, Key).Should().BeNull();
    }

    [Fact]
    public void Encrypted_WithAnotherKey_IsNull()
    {
        string cipher = LegacySurveyQuery.Encrypt("uid=7&eid=8", Key);

        LegacySurveyQuery.ParseEncrypted(cipher, Convert.ToBase64String(new byte[32])).Should().BeNull();
    }

    /// <summary><c>ERS.Common.Helper.CryptoHelperService.EncryptString</c>, as ers-api runs it.</summary>
    private static string ErsEncrypt(string text, string keyString)
    {
        byte[] key = Convert.FromBase64String(keyString);
        using Aes aes = Aes.Create();
        aes.Key = key;
        aes.GenerateIV();
        using var encryptor = aes.CreateEncryptor(aes.Key, aes.IV);
        using var stream = new MemoryStream();
        using (var crypto = new CryptoStream(stream, encryptor, CryptoStreamMode.Write))
        using (var writer = new StreamWriter(crypto))
        {
            writer.Write(text);
        }

        byte[] content = stream.ToArray();
        return Convert.ToBase64String([.. aes.IV, .. content]);
    }

    [Fact]
    public void FamilyInfo_ReadsValuesAsTheOldPagesNewtonsoftDid()
    {
        var values = LegacySurveyQuery.ReadFamilyInfo("{\"first_name\":\"Asha\",\"age\":42,\"height\":1.5,\"member\":true,\"middle\":null,\"tags\":[1]}");

        values.Should().BeEquivalentTo(new Dictionary<string, string?>
        {
            ["first_name"] = "Asha",
            ["age"] = "42",
            ["height"] = "1.5",
            ["member"] = "True",
            ["middle"] = null
        });
    }

    [Fact]
    public void FamilyInfo_IsDecodedOnceMore_WhenItIsNotJsonAsIs()
    {
        LegacySurveyQuery.ReadFamilyInfo("%7B%22city%22%3A%22Edison%22%7D")
            .Should().BeEquivalentTo(new Dictionary<string, string?> { ["city"] = "Edison" });
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("\"text\"")]
    public void FamilyInfo_ThatIsNoJsonObject_IsNull(string familyInfo)
    {
        LegacySurveyQuery.ReadFamilyInfo(familyInfo).Should().BeNull();
    }
}
