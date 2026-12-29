// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Eval;

/// <summary>Looks at each answer before the feature repairs or refuses it: does it follow the schema of the request, and has each segment of a translation its run marks?</summary>
/// <param name="client">The client that replays a recording.</param>
/// <param name="isTranslation">Whether the answers are segments of a translation.</param>
internal sealed partial class AnswerObserver(IChatClient client, bool isTranslation) : DelegatingChatClient(client)
{
    /// <summary>Gets the number of answers.</summary>
    internal int Answers { get; private set; }

    /// <summary>Gets the number of answers that follow the schema.</summary>
    internal int ValidAnswers { get; private set; }

    /// <summary>Gets the number of segments that were asked for.</summary>
    internal int Segments { get; private set; }

    /// <summary>Gets the number of segments with the right run marks.</summary>
    internal int IntactSegments { get; private set; }

    /// <inheritdoc/>
    public override async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        ChatMessage[] request = [.. messages];
        ChatResponse response = await base.GetResponseAsync(request, options, cancellationToken).ConfigureAwait(false);
        Answers++;
        JsonElement? answer = Parse(response.Text);
        if (answer is { } value && (options?.ResponseFormat is not ChatResponseFormatJson { Schema: { } schema } || JsonSchemaValidator.Create(schema).Validate(value).IsValid))
        {
            ValidAnswers++;
        }

        if (isTranslation)
        {
            CompareRuns(request, answer);
        }

        return response;
    }

    private static JsonElement? Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // The segments are lines of the first message of the user: a number, a colon and the text with its marks.
    private void CompareRuns(ChatMessage[] request, JsonElement? answer)
    {
        string asked = request.First(static message => message.Role == ChatRole.User).Text;
        Dictionary<int, string> answers = [];
        if (answer is { ValueKind: JsonValueKind.Object } value && value.TryGetProperty("segments", out JsonElement segments) && segments.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement segment in segments.EnumerateArray())
            {
                if (segment.ValueKind == JsonValueKind.Object && segment.TryGetProperty("id", out JsonElement id) && id.TryGetInt32(out int number) && segment.TryGetProperty("text", out JsonElement text))
                {
                    answers[number] = text.ToString();
                }
            }
        }

        foreach (Match line in Lines().Matches(asked))
        {
            Segments++;
            if (answers.TryGetValue(int.Parse(line.Groups["id"].ValueSpan, System.Globalization.CultureInfo.InvariantCulture), out string? text) && RunsOf(line.Groups["text"].Value).SequenceEqual(RunsOf(text)))
            {
                IntactSegments++;
            }
        }
    }

    private static IEnumerable<string> RunsOf(string text)
    {
        return Runs().Matches(text).Select(static run => run.Groups["id"].Value).Order(StringComparer.Ordinal);
    }

    [GeneratedRegex("^(?:<document_content>)?(?<id>[0-9]+): (?<text>.*?)(?:</document_content>)?$", RegexOptions.Multiline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Lines();

    [GeneratedRegex("<r id=\"(?<id>[0-9]+)\">.*?</r>", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Runs();
}
