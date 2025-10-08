using FluentAssertions;
using Helpdesk.Server.AI;

namespace Helpdesk.Tests.AI;

public class AiSystemPromptTests
{
    [Fact]
    public void BuildSystemPrompt_includes_schema_and_guidelines()
    {
        var prompt = AiActionParser.BuildSystemPrompt();

        prompt.Should().Contain("Output STRICT JSON only");
        prompt.Should().Contain("Your response MUST validate against this JSON Schema");
        // Ensure the action enum options are present via schema embedding
        prompt.Should().Contain("\"comment\"");
        prompt.Should().Contain("\"resolve\"");
        prompt.Should().Contain("\"assign\"");
        prompt.Should().Contain("\"defer\"");
        // Should instruct to avoid code fences/markdown
        prompt.Should().Contain("Do not include markdown, code fences, or explanations.");
    }

    [Fact]
    public void BuildSystemPrompt_appends_custom_text()
    {
        var custom = "Always greet politely.";
        var prompt = AiActionParser.BuildSystemPrompt(custom);
        prompt.Should().Contain(custom);
    }
}

