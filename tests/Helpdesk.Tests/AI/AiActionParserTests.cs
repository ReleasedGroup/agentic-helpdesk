using FluentAssertions;
using Helpdesk.Server.AI;

namespace Helpdesk.Tests.AI;

public class AiActionParserTests
{
    [Theory]
    [InlineData("{\"action\":\"comment\",\"content\":\"Hello\"}", "comment")]
    [InlineData("{\"action\":\"resolve\",\"reason\":\"Reboot fixes it\"}", "resolve")]
    [InlineData("```json\n{\n  \"action\": \"assign\",\n  \"reason\": \"Human network engineer required\"\n}\n```", "assign")]
    public void Parses_valid_payloads(string output, string expected)
    {
        var (action, ok, error) = AiActionParser.Parse(output);
        ok.Should().BeTrue();
        error.Should().BeNull();
        action.Action.Should().Be(expected);
    }

    [Fact]
    public void Rejects_invalid_json_and_defers()
    {
        var (action, ok, error) = AiActionParser.Parse("not json at all");
        ok.Should().BeFalse();
        action.Action.Should().Be("defer");
        action.Reason.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Rejects_unknown_action_and_defers()
    {
        var (action, ok, error) = AiActionParser.Parse("{\"action\":\"delete\"}");
        ok.Should().BeFalse();
        error.Should().Contain("Unknown action");
        action.Action.Should().Be("defer");
    }

    [Fact]
    public void Validates_kbLinks_shape()
    {
        var (action, ok, error) = AiActionParser.Parse("{\"action\":\"comment\",\"kbLinks\":[\"/kb/1\",123]}");
        ok.Should().BeFalse();
        error.Should().Contain("items must be strings");
        action.Action.Should().Be("defer");
    }

    [Fact]
    public void Exposes_json_schema_with_expected_enum_values()
    {
        var schema = AiActionParser.ActionJsonSchema;
        schema.Should().Contain("\"comment\"");
        schema.Should().Contain("\"resolve\"");
        schema.Should().Contain("\"assign\"");
        schema.Should().Contain("\"defer\"");
    }
}

