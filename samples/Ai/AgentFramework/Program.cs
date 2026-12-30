// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// An agent of Microsoft Agent Framework builds, edits and lints a deck with the tools of PowerSharp.Ai (docs/guides/ai-tools.md). The model is the fake chat
// client of the test kit; a program with a real model gives the agent the client of its provider instead.

using System.Globalization;
using System.Text.Json;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using PowerSharp;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;

using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 2 });
using IDisposable commits = session.Subscribe(static commit => Console.WriteLine(Line($"{commit.Kind} by {commit.Origin ?? "the program"}")));

// 1. The tools are AIFunction objects, which an agent takes as they are.
AITool[] tools = [.. PowerSharpTools.Create(new ToolsetOptions { Session = session, Origin = "agent", MaxResultTokens = 4_000 })];

// 2. The script of the fake model: what it asks for, turn by turn.
using ScriptedChatClient model = new ChatScript()
    .Turn(static turn => turn.ExpectToolsInclude("build_from_outline", "apply_operations", "lint_presentation").RespondWithFunctionCall("build_from_outline", Arguments("""
        {
          "outline": {
            "title": "Plan for spring",
            "slides": [
              { "kind": "title", "title": "Plan for spring" },
              { "kind": "bullets", "title": "Goals", "bullets": [{ "text": "Open the second shop" }, { "text": "Train four people" }] }
            ]
          }
        }
        """)))
    .Turn(static turn => turn.RespondWithFunctionCall("apply_operations", Arguments("""{"ops":[{"op":"replaceText","find":"spring","replace":"summer"}]}""")))
    .Turn(static turn => turn.RespondWithFunctionCall("lint_presentation", Arguments("{}")))
    .Respond("The plan is now for summer, and the deck was checked.")
    .CreateClient();

// 3. The agent calls the tools itself and sends the model their results.
var agent = new ChatClientAgent(model, instructions: "You edit presentations with your tools and check them afterwards.", name: "deck-agent", tools: tools);
AgentResponse answer = await agent.RunAsync("Make a deck of our spring plan, then move the plan to summer.");
model.VerifyAllConsumed();

FunctionCallContent[] calls = [.. answer.Messages.SelectMany(static message => message.Contents).OfType<FunctionCallContent>()];
foreach (FunctionCallContent call in calls)
{
    FunctionResultContent result = answer.Messages.SelectMany(static message => message.Contents).OfType<FunctionResultContent>().Single(item => item.CallId == call.CallId);
    Console.WriteLine("called: " + call.Name);
    if (call.Name == "lint_presentation")
    {
        JsonElement[] findings = [.. JsonElement.Parse((string)result.Result!).GetProperty("findings").EnumerateArray()];
        Console.WriteLine("lint: " + string.Join(", ", findings.Select(static finding => $"{finding.GetProperty("ruleId")} ({finding.GetProperty("severity")})")));
    }
}

Console.WriteLine("answer: " + answer.Text);

// 4. The program saves the deck itself, so the model needs no access to files.
OpenDeckInfo open = session.GetDecks()[0];
IReadOnlyList<string?> titles = await session.ReadAsync(open.Deck, static presentation => presentation.Slides.Select(static slide => slide.GetTitle()).ToArray());
Console.WriteLine("slides: " + string.Join(", ", titles));

using var file = new MemoryStream();
await session.SaveAsync(open.Deck, file, DocumentFormat.Pptx);
Console.WriteLine(Line($"saved: {file.Length > 0}"));

static Dictionary<string, object?> Arguments(string json)
{
    return JsonElement.Parse(json).EnumerateObject().ToDictionary(static member => member.Name, static object? (member) => member.Value);
}

static string Line(FormattableString text)
{
    return text.ToString(CultureInfo.InvariantCulture);
}
