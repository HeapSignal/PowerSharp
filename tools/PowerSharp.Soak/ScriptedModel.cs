// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.AI;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Models;

namespace PowerSharp.Soak;

/// <summary>
/// A model that follows a script: it talks for a second, sets the title that the person asks for with the tool of the agent, and says that it is done. It holds nothing, so one serves all runs.
/// </summary>
internal sealed class ScriptedModel : IServerChatClientFactory, IChatClient
{
    private const string Marker = "TITLE ";
    private const int Words = 10;

    private static readonly TimeSpan s_pause = TimeSpan.FromMilliseconds(100);

    public string DisplayName => "Script";

    /// <summary>Gets the text with which a person asks for a title.</summary>
    public static string Ask(string slide, string title)
    {
        return Marker + slide + " " + title;
    }

    public IChatClient CreateClient(RunContext run)
    {
        return this;
    }

    public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Title")));
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ChatMessage[] all = [.. messages];
        for (int i = 0; i < Words; i++)
        {
            await Task.Delay(s_pause, cancellationToken);
            yield return new ChatResponseUpdate(ChatRole.Assistant, "word ");
        }

        bool isDone = all.Any(static message => message.Contents.Any(static content => content is FunctionResultContent));
        if (!isDone)
        {
            string text = all.Last(static message => message.Role == ChatRole.User && message.Text.Contains(Marker, StringComparison.Ordinal)).Text;
            string[] words = text[(text.LastIndexOf(Marker, StringComparison.Ordinal) + Marker.Length)..].Split([' ', '\n', '<'], 3);
            var operations = JsonElement.Parse("[{\"op\":\"setText\",\"target\":\"" + words[0] + "/shape:2\",\"text\":\"" + words[1] + "\"}]");
            yield return new ChatResponseUpdate(ChatRole.Assistant, [new FunctionCallContent("call-1", "apply_operations", new Dictionary<string, object?>(StringComparer.Ordinal) { ["ops"] = operations })]);
        }

        yield return new ChatResponseUpdate { Role = ChatRole.Assistant, FinishReason = isDone ? ChatFinishReason.Stop : ChatFinishReason.ToolCalls };
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
    {
        return null;
    }

    public void Dispose()
    {
    }
}

/// <summary>The body with which a front end starts a run over AG-UI.</summary>
internal sealed record SoakRunInput(
    string ThreadId, string RunId, SoakEmpty State, IReadOnlyList<SoakMessage> Messages, IReadOnlyList<SoakEmpty> Tools, IReadOnlyList<SoakEmpty> Context, SoakEmpty ForwardedProps);

/// <summary>A message of a person.</summary>
internal sealed record SoakMessage(string Id, string Role, string Content);

/// <summary>An empty object.</summary>
internal sealed record SoakEmpty;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SoakRunInput))]
internal sealed partial class SoakJsonContext : JsonSerializerContext
{
}
