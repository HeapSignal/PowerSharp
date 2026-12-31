# Put the deck agent into your own application

`PowerSharp.Agents` is the agent host without a web server: workspaces with decks, conversations, runs of the agent, questions to a person, undo. [Agent protocols](agent-protocols.md) has the ready doors for AG-UI and A2A. This page shows a transport of your own, for example a message queue, a desktop window or a protocol that your company has.

The sample [CustomTransport](../../samples/Agents/CustomTransport/LineTransport.cs) is the whole thing: lines of JSON over two pipes, with a client that knows nothing of PowerSharp. It runs without a model.

<!-- snippet-context
static IChatClient chatClient = null!;
static string dataRoot = null!;
static string subject = null!;
static AgentHost host = null!;
static Principal principal = null!;
static WorkspaceInfo workspace = null!;
static ThreadInfo thread = null!;
static CancellationToken cancellationToken = default;
static Task SendAsync(string json) => Task.CompletedTask;
static Task<bool> AskPersonAsync(Interaction question) => Task.FromResult(false);
-->

The examples need the package `PowerSharp.Agents` and these namespaces:

```csharp
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Agents;
```

They use what your program has already: `chatClient` (`IChatClient`), `dataRoot` (`string`), `subject` (`string`) and `cancellationToken` (`CancellationToken`).

## Create the host

```csharp
using var stores = FileSystemStores.Open(dataRoot);
await using var host = new AgentHost(new AgentHostOptions
{
    ChatClientFactory = run => chatClient,
    WorkspaceStore = stores.Workspaces,
    ThreadStore = stores.Threads,
    ArtifactStore = stores.Artifacts,
});
```

One host for the process is enough, and one process at a time can use a data root. Without stores everything is in memory.

## Who is asking

Every call takes a `Principal`, and the host never gives one person what belongs to another. Make it from what your application has authenticated. A name that a client sent in a message is no identity.

```csharp
var principal = new Principal(subject);
WorkspaceInfo workspace = await host.Workspaces.CreateAsync(principal, "Plan");
ThreadInfo thread = await host.Threads.CreateAsync(principal, workspace.Id);
```

## A run and its events

```csharp
RunFinished? finished = null;
await foreach (AgentEvent item in host.StartRunAsync(new RunRequest(principal, workspace.Id, thread.Id, [new TextInput("Make the titles shorter.")]), cancellationToken))
{
    await SendAsync(item.ToJson());
    finished = item as RunFinished;
}
```

- `AgentEvent.ToJson` writes an event with its `type`. Send that, or translate the events that your protocol has and leave out the others.
- The last event is `RunFinished` or `RunFailed`. The failure has a code; why the model failed goes to `RunFailure` in the host only, because such a text can hold a key or an address.
- Every event has a `Sequence`. A client that lost its connection goes on with `AttachAsync(principal, runId, lastSequence)`: the run does not end with the stream.
- One run at a time works on a workspace. A second one is refused with a code, so show that and do not try again in a loop.

## Questions to a person

A run that needs a person ends with `Interactions`. Nothing is changed before the answer.

```csharp
RunFinished finished = await host.StartRunAsync(new RunRequest(principal, workspace.Id, thread.Id, [new TextInput("Delete the last slide.")]), cancellationToken).OfType<RunFinished>().SingleAsync(cancellationToken);
List<InteractionResponse> answers = [];
foreach (Interaction question in finished.Interactions)
{
    bool approved = await AskPersonAsync(question);
    answers.Add(new InteractionResponse(question.Id, InteractionStatus.Resolved, JsonElement.Parse(approved ? """{"approved":true}""" : """{"approved":false}""")));
}

await foreach (AgentEvent item in host.ResumeRunAsync(new ResumeRequest(principal, finished.RunId, answers), cancellationToken))
{
    await SendAsync(item.ToJson());
}
```

Show the payload of the question, not only its title: it says what the change does to which slides. The answer has to come from a person. A transport that answers by itself takes away the protection that the approval gives. `AgentHostOptions` has the policy that decides what needs one.

## The state for a front end

`GetStateAsync` gives the state of a workspace as a front end shows it, and `WatchAsync` goes on from its `Seq` with changes, whoever made them: the person, the agent or another door. When a reader falls too far behind the stream ends; call `WatchAsync` again with the last sequence.

## Checklist for a transport

1. The principal comes from your authentication, for each message or connection.
2. Limits for the size and number of messages apply before they are read as JSON.
3. Errors go out as codes. Exceptions, paths and the text of others do not.
4. The end of a connection does not end a run; `CancelRunAsync` is for a person who asks for it.
5. Questions reach a person, and a text such as "yes" is no answer to an approval.
