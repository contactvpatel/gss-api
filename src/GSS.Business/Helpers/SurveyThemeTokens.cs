using System.Buffers;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GSS.Business.Helpers;

/// <summary>
/// The design tokens a survey theme is made of, as a flat map of token path (<c>color.primary</c>) to JSON value. A
/// theme has every token; a survey's overrides have some. The UI turns resolved tokens into CSS; the API only checks
/// them, so a stored value is always one the renderer understands.
/// </summary>
public static class SurveyThemeTokens
{
    /// <summary>The least contrast of white text on the primary color (WCAG AA, normal text).</summary>
    public const double MinimumContrast = 4.5;

    /// <summary>Name of the built-in GSS default theme, which has no row.</summary>
    public const string DefaultThemeName = "GSS default";

    /// <summary>Font families the renderer bundles.</summary>
    public static readonly IReadOnlyList<string> FontFamilies = ["Inter", "Ovo", "Noto Serif", "Mukta"];

    /// <summary>Every token, by path.</summary>
    public static readonly IReadOnlyDictionary<string, TokenRule> Rules = new Dictionary<string, TokenRule>(StringComparer.Ordinal)
    {
        ["color.primary"] = TokenRule.Color(),
        ["color.background"] = TokenRule.Choice("theme", "light", "medium", "dark", "grey"),
        ["background.kind"] = TokenRule.Choice("solid", "dots", "grid", "stripes", "image"),
        ["background.color"] = TokenRule.Color(checkContrast: false),
        ["background.patternColor"] = TokenRule.Color(checkContrast: false),
        ["background.imageAssetId"] = TokenRule.AssetId(),
        ["header.layout"] = TokenRule.Choice("banner", "cover", "plain"),
        ["header.align"] = TokenRule.Choice("left", "center"),
        ["header.imageAssetId"] = TokenRule.AssetId(),
        ["header.logoAssetId"] = TokenRule.AssetId(),
        ["header.logoPosition"] = TokenRule.Choice("above", "beside", "right"),
        ["font.family"] = TokenRule.Choice([.. FontFamilies]),
        ["font.size.heading"] = TokenRule.Integer(20, 40),
        ["font.size.question"] = TokenRule.Integer(14, 22),
        ["font.size.text"] = TokenRule.Integer(13, 20),
        ["card.style"] = TokenRule.Choice("flat", "outlined", "elevated") with { Advanced = true },
        ["card.radius"] = TokenRule.Integer(0, 32) with { Advanced = true },
        ["density"] = TokenRule.Choice("compact", "comfortable", "spacious") with { Advanced = true },
        ["choices"] = TokenRule.Choice("boxes", "chips") with { Advanced = true },
        ["buttons.align"] = TokenRule.Choice("left", "right", "split", "center", "stretch") with { Advanced = true },
        ["buttons.shape"] = TokenRule.Choice("rounded", "pill", "square") with { Advanced = true },
        ["progressBar"] = TokenRule.Boolean()
    };

    /// <summary>The built-in GSS default theme: every token.</summary>
    public static readonly IReadOnlyDictionary<string, JsonElement> Defaults = Values(new JsonObject
    {
        ["color.primary"] = "#322D2D",
        ["color.background"] = "theme",
        ["background.kind"] = "solid",
        ["background.color"] = "#FAF8F5",
        ["background.patternColor"] = "#E7E1DA",
        ["background.imageAssetId"] = null,
        ["header.layout"] = "plain",
        ["header.align"] = "left",
        ["header.imageAssetId"] = null,
        ["header.logoAssetId"] = null,
        ["header.logoPosition"] = "above",
        ["font.family"] = "Inter",
        ["font.size.heading"] = 28,
        ["font.size.question"] = 16,
        ["font.size.text"] = 15,
        ["card.style"] = "flat",
        ["card.radius"] = 8,
        ["density"] = "comfortable",
        ["choices"] = "boxes",
        ["buttons.align"] = "split",
        ["buttons.shape"] = "rounded",
        ["progressBar"] = false
    });

    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");
    private static readonly JsonSerializerOptions WriteOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonDocumentOptions ReadOptions = new() { AllowDuplicateProperties = false };

    /// <summary>What kind of value a token holds.</summary>
    public enum TokenKind
    {
        /// <summary>A <c>#RRGGBB</c> color.</summary>
        Color,

        /// <summary>One of <see cref="TokenRule.Options"/>.</summary>
        Choice,

        /// <summary>A whole number from <see cref="TokenRule.Min"/> to <see cref="TokenRule.Max"/>.</summary>
        Integer,

        /// <summary>True or false.</summary>
        Boolean,

        /// <summary>An uploaded image's ID, or null for none.</summary>
        AssetId
    }

    /// <summary>What one token may hold.</summary>
    /// <param name="Kind">The kind of value.</param>
    /// <param name="Options">The values a choice may take.</param>
    /// <param name="Min">The least whole number.</param>
    /// <param name="Max">The greatest whole number.</param>
    /// <param name="CheckContrast">A color white text is written on, so it must contrast with white.</param>
    /// <param name="Advanced">Set on the designer's Advanced level only.</param>
    public sealed record TokenRule(
        TokenKind Kind, IReadOnlyList<string> Options, int Min, int Max, bool CheckContrast, bool Advanced = false)
    {
        internal static TokenRule Color(bool checkContrast = true) => new(TokenKind.Color, [], 0, 0, checkContrast);

        internal static TokenRule Choice(params string[] options) => new(TokenKind.Choice, options, 0, 0, false);

        internal static TokenRule Integer(int min, int max) => new(TokenKind.Integer, [], min, max, false);

        internal static TokenRule Boolean() => new(TokenKind.Boolean, [], 0, 0, false);

        internal static TokenRule AssetId() => new(TokenKind.AssetId, [], 0, 0, false);
    }

    /// <summary>Why <paramref name="value"/> can't be stored at <paramref name="path"/>; null when it can.</summary>
    public static string? Check(string path, JsonElement value)
    {
        if (!Rules.TryGetValue(path, out var rule))
        {
            return $"'{path}' is not a design setting.";
        }

        switch (rule.Kind)
        {
            case TokenKind.Color:
                if (value.ValueKind != JsonValueKind.String || !IsHexColor(value.GetString()!))
                {
                    return $"'{path}' must be a color like #A33A3A.";
                }

                return rule.CheckContrast && ContrastWithWhite(value.GetString()!) < MinimumContrast
                    ? $"'{path}' is too light: white text on it must have a contrast of at least {MinimumContrast.ToString(CultureInfo.InvariantCulture)}:1."
                    : null;
            case TokenKind.Choice:
                return value.ValueKind == JsonValueKind.String && rule.Options.Contains(value.GetString(), StringComparer.Ordinal)
                    ? null
                    : $"'{path}' must be one of: {string.Join(", ", rule.Options)}.";
            case TokenKind.Integer:
                return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)
                    && number >= rule.Min && number <= rule.Max
                    ? null
                    : $"'{path}' must be a whole number from {rule.Min} to {rule.Max}.";
            case TokenKind.Boolean:
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : $"'{path}' must be true or false.";
            default:
                // Whether the image exists, and belongs to the right department, is checked by the service.
                return value.ValueKind == JsonValueKind.Null
                    || (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int id) && id > 0)
                    ? null
                    : $"'{path}' must be an uploaded image's ID, or null for none.";
        }
    }

    /// <summary>The image IDs the tokens reference, each once, in order.</summary>
    public static IReadOnlyList<int> AssetIds(IReadOnlyDictionary<string, JsonElement> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        return [.. tokens
            .Where(t => Rules.TryGetValue(t.Key, out var rule) && rule.Kind == TokenKind.AssetId)
            .Where(t => t.Value.ValueKind == JsonValueKind.Number && t.Value.TryGetInt32(out int id) && id > 0)
            .Select(t => t.Value.GetInt32())
            .Distinct()
            .Order()];
    }

    /// <summary>The value as stored: a color in upper case, anything else as given.</summary>
    public static JsonElement Normalize(string path, JsonElement value)
    {
        return Rules.TryGetValue(path, out var rule) && rule.Kind == TokenKind.Color && value.ValueKind == JsonValueKind.String
            ? JsonSerializer.SerializeToElement(value.GetString()!.ToUpperInvariant())
            : value.Clone();
    }

    /// <summary>A theme's tokens: the built-in defaults, with each stored token that is valid in their place.</summary>
    public static IReadOnlyDictionary<string, JsonElement> ParseTheme(string? json)
    {
        Dictionary<string, JsonElement> tokens = new(Defaults, StringComparer.Ordinal);
        foreach (var (path, value) in ParseOverrides(json))
        {
            tokens[path] = value;
        }

        return tokens;
    }

    /// <summary>The valid tokens of the stored JSON; empty when it can't be read (stored data is never trusted).</summary>
    public static IReadOnlyDictionary<string, JsonElement> ParseOverrides(string? json)
    {
        Dictionary<string, JsonElement> tokens = new(StringComparer.Ordinal);
        if (Read(json) is not JsonObject root)
        {
            return tokens;
        }

        foreach (var (path, node) in root)
        {
            var value = node is null ? JsonSerializer.SerializeToElement<object?>(null) : JsonSerializer.SerializeToElement(node);
            if (Check(path, value) is null)
            {
                tokens[path] = Normalize(path, value);
            }
        }

        return tokens;
    }

    /// <summary>The stored lock list, known paths only; empty when it can't be read.</summary>
    public static IReadOnlyList<string> ParseLocks(string? json)
    {
        return Read(json) is JsonArray paths
            ? [.. paths.OfType<JsonValue>()
                .Where(p => p.GetValueKind() == JsonValueKind.String)
                .Select(p => p.GetValue<string>())
                .Where(Rules.ContainsKey)
                .Distinct(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>The tokens as stored: a JSON object with the paths in order, so equal maps store equal text.</summary>
    public static string Serialize(IReadOnlyDictionary<string, JsonElement> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        JsonObject root = [];
        foreach (var (path, value) in tokens.OrderBy(t => t.Key, StringComparer.Ordinal))
        {
            root[path] = JsonNode.Parse(value.GetRawText());
        }

        return root.ToJsonString(WriteOptions);
    }

    /// <summary>WCAG contrast ratio of white on the <c>#RRGGBB</c> color.</summary>
    public static double ContrastWithWhite(string hex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(hex);
        int rgb = int.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        double luminance = (0.2126 * Channel(rgb >> 16)) + (0.7152 * Channel(rgb >> 8)) + (0.0722 * Channel(rgb));
        return 1.05 / (luminance + 0.05);
    }

    private static double Channel(int value)
    {
        double c = (value & 0xFF) / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static bool IsHexColor(string text)
    {
        return text.Length == 7 && text[0] == '#' && !text.AsSpan(1).ContainsAnyExcept(HexDigits);
    }

    private static Dictionary<string, JsonElement> Values(JsonObject tokens)
    {
        return tokens.ToDictionary(
            t => t.Key,
            t => t.Value is null ? JsonSerializer.SerializeToElement<object?>(null) : JsonSerializer.SerializeToElement(t.Value),
            StringComparer.Ordinal);
    }

    private static JsonNode? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(json, documentOptions: ReadOptions);
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }
}
