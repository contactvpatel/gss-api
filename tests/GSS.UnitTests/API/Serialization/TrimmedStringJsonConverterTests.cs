using System.Text.Json;
using FluentAssertions;
using GSS.Api.Serialization;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.API.Serialization;

/// <summary>Request strings are read without surrounding whitespace; names and keys, and every write, are untouched.</summary>
[Trait("Category", TestCategories.Unit)]
public class TrimmedStringJsonConverterTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new TrimmedStringJsonConverter() }
    };

    [Fact]
    public void Read_TrimsEveryStringValue_InPropertiesListsAndDictionaries()
    {
        const string json = """
            {"name":"  Yes \t","note":null,"tags":[" a ","b "],"translations":{" gu ":{"name":"\n હા "}}}
            """;

        var probe = JsonSerializer.Deserialize<Probe>(json, JsonOptions)!;

        probe.Name.Should().Be("Yes");
        probe.Note.Should().BeNull();
        probe.Tags.Should().Equal("a", "b");
        probe.Translations.Should().ContainSingle()
            .Which.Should().Be(new KeyValuePair<string, ProbeTranslation>(" gu ", new ProbeTranslation { Name = "હા" }),
                because: "a dictionary key is not a value: an unsupported language code is reported, never silently fixed");
    }

    [Fact]
    public void Read_ABlankValue_IsEmpty()
    {
        JsonSerializer.Deserialize<Probe>("""{"name":"   "}""", JsonOptions)!.Name.Should().BeEmpty();
    }

    [Fact]
    public void Write_KeepsTheValueAsItIs()
    {
        JsonSerializer.Serialize(new Probe { Name = " Yes " }, JsonOptions).Should().Contain("\"name\":\" Yes \"");
    }

    private sealed record Probe
    {
        public string Name { get; init; } = string.Empty;

        public string? Note { get; init; }

        public IReadOnlyList<string> Tags { get; init; } = [];

        public IReadOnlyDictionary<string, ProbeTranslation>? Translations { get; init; }
    }

    private sealed record ProbeTranslation
    {
        public string Name { get; init; } = string.Empty;
    }
}
