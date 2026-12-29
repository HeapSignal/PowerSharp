// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The agent host behind a transport that PowerSharp does not have: lines of JSON over two pipes (LineTransport.cs). The client below is the other end of the
// connection. It knows the lines only, and nothing of PowerSharp.

using System.IO.Pipelines;
using System.Text.Json;
using CustomTransport;
using DeckAgent;
using PowerSharp.Agents;

const string Outline = """
    { "outline": { "title": "Plan for spring", "slides": [ { "kind": "title", "title": "Plan for spring" }, { "kind": "bullets", "title": "Goals", "bullets": [{ "text": "Open the second shop" }] } ] } }
    """;

using var model = new PlannedModel(("build_from_outline", Outline), (null, "The deck has a title and your goal."));
await using var host = new AgentHost(new AgentHostOptions { ChatClientFactory = _ => model });

// A real transport makes the principal from what it has authenticated, and never from the lines.
var principal = new Principal("sample-user");
WorkspaceInfo workspace = await host.Workspaces.CreateAsync(principal, "Plan");
ThreadInfo thread = await host.Threads.CreateAsync(principal, workspace.Id);

var toServer = new Pipe();
var toClient = new Pipe();
using var serverInput = new StreamReader(toServer.Reader.AsStream());
using var clientInput = new StreamReader(toClient.Reader.AsStream());
Task server = ServeAsync();

await using (var clientOutput = new StreamWriter(toServer.Writer.AsStream()) { AutoFlush = true })
{
    await clientOutput.WriteLineAsync("""{"text":"Make a short deck about our plan for spring."}""");
    while (await clientInput.ReadLineAsync() is { } line)
    {
        using var message = JsonDocument.Parse(line);
        JsonElement item = message.RootElement;
        string type = item.GetProperty("type").GetString()!;
        if (type is "toolCallResult" or "runFinished")
        {
            Console.WriteLine(type);
        }

        if (type == "runFinished")
        {
            string[] questions = [.. item.GetProperty("interactions").EnumerateArray().Select(static question => question.GetProperty("id").GetString()!)];
            if (questions.Length == 0)
            {
                break;
            }

            Console.WriteLine($"questions: {questions.Length}, all approved");
            await clientOutput.WriteLineAsync("{\"answers\":{" + string.Join(',', questions.Select(static id => $"\"{id}\":true")) + "}}");
        }
    }
}

await server;
Console.WriteLine($"slides {(await host.Workspaces.GetAsync(principal, workspace.Id)).SlideCount}");

async Task ServeAsync()
{
    await using var output = new StreamWriter(toClient.Writer.AsStream());
    await new LineTransport(host, principal, workspace.Id, thread.Id).ServeAsync(serverInput, output, CancellationToken.None);
}
