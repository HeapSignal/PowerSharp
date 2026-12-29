// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agents;

namespace CustomTransport;

/// <summary>
/// A door of its own for the agent host: one JSON object on each line, over any reader and writer (a pipe, a socket, a message queue).
/// <c>{"text":"..."}</c> starts a run, <c>{"answers":{"&lt;id&gt;":true}}</c> answers the questions of the last one. Every event of the run goes out as a line.
/// </summary>
internal sealed class LineTransport(AgentHost host, Principal principal, string workspaceId, string threadId)
{
    /// <summary>Serves one client until its input ends.</summary>
    public async Task ServeAsync(TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        string? waiting = null;
        while (await input.ReadLineAsync(cancellationToken) is { } line)
        {
            IAsyncEnumerable<AgentEvent> events;
            try
            {
                using var message = JsonDocument.Parse(line);
                if (message.RootElement.TryGetProperty("answers", out JsonElement answers) && waiting is not null)
                {
                    InteractionResponse[] responses =
                    [
                        .. answers.EnumerateObject().Select(static answer =>
                            new InteractionResponse(answer.Name, InteractionStatus.Resolved, JsonElement.Parse(answer.Value.GetBoolean() ? """{"approved":true}""" : """{"approved":false}"""))),
                    ];
                    events = host.ResumeRunAsync(new ResumeRequest(principal, waiting, responses), cancellationToken);
                }
                else
                {
                    events = host.StartRunAsync(new RunRequest(principal, workspaceId, threadId, [new TextInput(message.RootElement.GetProperty("text").GetString()!)]), cancellationToken);
                }
            }
            catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                // The text of the client does not go back: a client may be shown what another one wrote.
                await output.WriteLineAsync("""{"error":"The line is not a message."}""");
                continue;
            }

            waiting = null;
            try
            {
                await foreach (AgentEvent item in events)
                {
                    await output.WriteLineAsync(item.ToJson());
                    await output.FlushAsync(cancellationToken);
                    if (item is RunFinished { Interactions.Count: > 0 } finished)
                    {
                        waiting = finished.RunId;
                    }
                }
            }
            catch (AgentHostException exception)
            {
                // The code is made for clients; docs/diagnostics says what each one means.
                await output.WriteLineAsync($$"""{"error":"{{exception.Code}}"}""");
            }
        }
    }
}
