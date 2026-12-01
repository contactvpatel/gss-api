using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Web;
using GSS.Business.Models;

namespace GSS.Business.Helpers;

/// <summary>
/// Reads the query string of an old survey URL the way the old MVC page did (<c>SurveyEntryController</c>):
/// <list type="bullet">
/// <item>Plain (EMS; gss-ui <c>/embed/legacy/{id}</c>, the old page's <c>SurveyEntry/Detail</c>): model binding, so
/// keys are case-insensitive and a blank or non-numeric number is missing (<c>uid</c> is then 0).</item>
/// <item>Encrypted (ERS; gss-ui <c>/embed/legacy/encrypted/{id}</c>, the old page's <c>SurveyEntry/SurveyDetail</c>):
/// the whole query is Base64 of a 16-byte IV followed by the AES-CBC ciphertext of the real query, under the shared
/// key. The decrypted text is lower-cased as a whole before it is read, so values such as <c>familyinfo</c> arrive
/// lower-cased, as before. Keys are matched case-insensitively, so <c>surveyOccurrenceId</c> is read (the old page
/// never matched it after lower-casing).</item>
/// </list>
/// </summary>
public static class LegacySurveyQuery
{
    /// <summary>Longest query read: far above any real URL, so a hostile one cannot cost much.</summary>
    public const int MaxLength = 8000;

    /// <summary>Reads a plain query string (without the leading <c>?</c>).</summary>
    public static LegacySurveyContext ParsePlain(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Read(HttpUtility.ParseQueryString(query.TrimStart('?')));
    }

    /// <summary>
    /// Decrypts and reads an encrypted query string (without the leading <c>?</c>); null when it cannot be decrypted
    /// with the key (the old page then showed "Decryption Failed").
    /// </summary>
    public static LegacySurveyContext? ParseEncrypted(string cipherText, string base64Key)
    {
        ArgumentNullException.ThrowIfNull(cipherText);
        ArgumentException.ThrowIfNullOrWhiteSpace(base64Key);

        string? plain = Decrypt(cipherText.TrimStart('?'), base64Key);
        return plain is null ? null : Read(HttpUtility.ParseQueryString(plain.ToLowerInvariant()));
    }

    /// <summary>
    /// Encrypts a query string the way ERS does: random IV, AES-CBC with PKCS7 padding, Base64 of IV + ciphertext.
    /// For tests and demo hosts only; GSS itself only decrypts.
    /// </summary>
    public static string Encrypt(string query, string base64Key)
    {
        ArgumentNullException.ThrowIfNull(query);
        using var aes = Aes.Create();
        aes.Key = Convert.FromBase64String(base64Key);
        aes.GenerateIV();
        byte[] cipher = aes.EncryptCbc(Encoding.UTF8.GetBytes(query), aes.IV);
        return Convert.ToBase64String([.. aes.IV, .. cipher]);
    }

    /// <summary>
    /// The text values of a link's <c>familyinfo</c> JSON object, by key; null when it is not a JSON object, as read
    /// as is or after one more URL decoding (the old page decoded once more). Values are read as the old page's
    /// Newtonsoft did into strings: numbers as invariant text, <c>true</c>/<c>false</c> as <c>True</c>/<c>False</c>,
    /// null as null. An object or array value is skipped.
    /// </summary>
    public static IReadOnlyDictionary<string, string?>? ReadFamilyInfo(string familyInfo)
    {
        ArgumentNullException.ThrowIfNull(familyInfo);
        foreach (string candidate in new[] { familyInfo, HttpUtility.UrlDecode(familyInfo) })
        {
            try
            {
                using var document = JsonDocument.Parse(candidate);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                Dictionary<string, string?> values = [];
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    switch (property.Value.ValueKind)
                    {
                        case JsonValueKind.String:
                            values[property.Name] = property.Value.GetString();
                            break;
                        case JsonValueKind.Number:
                            values[property.Name] = property.Value.TryGetInt64(out long whole)
                                ? whole.ToString(CultureInfo.InvariantCulture)
                                : property.Value.GetDouble().ToString(CultureInfo.InvariantCulture);
                            break;
                        case JsonValueKind.True:
                            values[property.Name] = bool.TrueString;
                            break;
                        case JsonValueKind.False:
                            values[property.Name] = bool.FalseString;
                            break;
                        case JsonValueKind.Null:
                            values[property.Name] = null;
                            break;
                        default:
                            break;
                    }
                }

                return values;
            }
            catch (JsonException)
            {
                // Not JSON as is; the next candidate is decoded once more.
            }
        }

        return null;
    }

    private static string? Decrypt(string cipherText, string base64Key)
    {
        byte[]? bytes = FromBase64(cipherText);
        if (bytes is null && cipherText.Contains('%', StringComparison.Ordinal))
        {
            // A proxy may have percent-encoded the raw Base64; never form-decode it ('+' is part of Base64).
            bytes = FromBase64(Uri.UnescapeDataString(cipherText));
        }

        if (bytes is null || bytes.Length <= 16)
        {
            return null;
        }

        try
        {
            using var aes = Aes.Create();
            aes.Key = Convert.FromBase64String(base64Key.Trim());
            byte[] plain = aes.DecryptCbc(bytes.AsSpan(16), bytes.AsSpan(0, 16));
            return Encoding.UTF8.GetString(plain);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static byte[]? FromBase64(string text)
    {
        byte[] buffer = new byte[(text.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(text.Trim(), buffer, out int length) ? buffer[..length] : null;
    }

    private static LegacySurveyContext Read(System.Collections.Specialized.NameValueCollection values)
    {
        // NameValueCollection from ParseQueryString compares keys case-insensitively, as MVC binding did.
        return new LegacySurveyContext
        {
            UserId = Int(values, "uid") ?? 0,
            PositionId = Int(values, "pid"),
            EventId = Int(values, "eid"),
            RoleId = Int(values, "rid"),
            EntityId = Int(values, "entityid"),
            GeoLevelId = Int(values, "gid"),
            DepartmentId = Int(values, "did"),
            SurveyOccurrenceId = Int(values, "surveyoccurrenceid"),
            ApplicationId = Text(values, "aid"),
            PersonId = Int(values, "prid"),
            PersonEntityId = Int(values, "peid"),
            FamilyInfo = Text(values, "familyinfo"),
            IsViewOnly = bool.TryParse(Text(values, "isviewonlymode"), out bool viewOnly) && viewOnly,
            Theme = Text(values, "theme")
        };
    }

    /// <summary>The first value of the key, trimmed; null when missing or blank.</summary>
    private static string? Text(System.Collections.Specialized.NameValueCollection values, string key)
    {
        string? value = values.GetValues(key)?.FirstOrDefault();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static int? Int(System.Collections.Specialized.NameValueCollection values, string key)
    {
        return int.TryParse(Text(values, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : null;
    }
}
