// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PowerSharp.AgentInterface;
using PowerSharp.Agents;
using PowerSharp.AgentServer;
using PowerSharp.AgentServer.Auth;
using PowerSharp.AgentServer.Composition;
using PowerSharp.AgentServer.Http;
using PowerSharp.AgentServer.Models;
using PowerSharp.Shapes;

namespace PowerSharp.Soak;

/// <summary>How much work the agent server gets.</summary>
/// <param name="Workspaces">The workspaces, all of them in memory.</param>
/// <param name="Runs">The runs at the same time.</param>
/// <param name="MemoryBytes">The memory limit of the server, which here has the clients in it as well.</param>
internal sealed record AgentServerLoadSettings(int Workspaces, int Runs, long MemoryBytes)
{
    /// <summary>Gets the load of NFR-AGT-006.</summary>
    public static AgentServerLoadSettings Default { get; } = new(200, 50, 4L << 30);
}

/// <summary>
/// The load test of the agent server (T41.17.01, NFR-AGT-006, TR-AGT-016). The server runs in this process on a port of the loopback address, with a model that follows a script. A round takes the
/// workspace that waits for the longest time and lets the agent change a title in it. In some rounds somebody watches who reads slowly, and in some the client goes away in the middle of the run,
/// which cancels it. The number of rounds at a time is the number of runs, and since each workspace has its turn, all of them stay in use.
/// </summary>
internal sealed class AgentServerLoad : IAsyncDisposable
{
    private const int WorkspacesPerPerson = 5;

    private static readonly TimeSpan s_patience = TimeSpan.FromMinutes(1);

    private readonly WebApplication _server;
    private readonly HttpClient _client;
    private readonly string _data;
    private readonly AgentServerLoadSettings _settings;
    private readonly ConcurrentQueue<Desk> _free = new();
    private readonly ConcurrentDictionary<string, Principal> _people = new(StringComparer.Ordinal);
    private long _rounds;
    private long _slowEvents;
    private long _changes;
    private int _mostRuns;

    private AgentServerLoad(WebApplication server, HttpClient client, string data, AgentServerLoadSettings settings)
    {
        _server = server;
        _client = client;
        _data = data;
        _settings = settings;
    }

    /// <summary>Gets the most runs that went on when another one had begun.</summary>
    internal int MostRuns => Volatile.Read(ref _mostRuns);

    /// <summary>Gets how many events the slow subscribers have read.</summary>
    internal long SlowEvents => Interlocked.Read(ref _slowEvents);

    /// <summary>Gets how many changes of decks the agent made.</summary>
    internal long Changes => Interlocked.Read(ref _changes);

    private AgentHost Host => _server.Services.GetRequiredService<HostComposition>().Host;

    /// <summary>Starts the server and makes the workspaces.</summary>
    /// <param name="decks">The files of the decks, which the workspaces get in turn.</param>
    /// <param name="folder">Where the server keeps its data. It is deleted at the end.</param>
    /// <param name="settings">How much there is to do.</param>
    public static async Task<AgentServerLoad> StartAsync(IReadOnlyList<string> decks, string folder, AgentServerLoadSettings settings)
    {
        ArgumentOutOfRangeException.ThrowIfZero(decks.Count);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(settings.Runs, settings.Workspaces);
        string data = Path.Combine(folder, "agent-server-" + Guid.NewGuid().ToString("N"));
        var options = new ServerOptions
        {
            DataRoot = data,
            WebRoot = Path.Combine(data, "no-web-app"),
            Addresses = [new ListenAddress(IPAddress.Loopback, false, 0, false)],
            AllowedHosts = ["127.0.0.1"],
            Limits = new ServerLimits
            {
                Runs = settings.Runs,
                RunsPerPrincipal = WorkspacesPerPerson,
                StreamsPerPrincipal = 2 * WorkspacesPerPerson,
                RequestsPerMinute = 1_000_000,
                MemoryBytes = settings.MemoryBytes,
            },
        };
        WebApplication server = AgentServerApplication.Build(options, static services => _ = services
            .AddSingleton<ITokenAuthentication>(new NamesAsTokens())
            .AddSingleton<IServerChatClientFactory>(new ScriptedModel())
            .AddLogging(static logging => logging.SetMinimumLevel(LogLevel.Warning)));
        await server.StartAsync();
        string address = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var client = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { BaseAddress = new Uri(address), Timeout = s_patience };
        var load = new AgentServerLoad(server, client, data, settings);
        try
        {
            for (int i = 0; i < settings.Workspaces; i++)
            {
                await load.AddWorkspaceAsync("person-" + (i / WorkspacesPerPerson).ToString(CultureInfo.InvariantCulture), decks[i % decks.Count]);
            }

            return load;
        }
        catch
        {
            await load.DisposeAsync();
            throw;
        }
    }

    /// <summary>Does one round: a run, by itself, with a slow subscriber, or with a client that goes away.</summary>
    /// <param name="name">Is not used: the workspaces take turns by themselves.</param>
    /// <returns>The same text each time.</returns>
    public string Work(string name)
    {
        return WorkAsync().GetAwaiter().GetResult();
    }

    /// <summary>Says what of NFR-AGT-006 does not hold at the end of a run.</summary>
    /// <param name="samples">The samples of the run.</param>
    /// <returns>The problems; none when everything holds.</returns>
    public async Task<IReadOnlyList<string>> CheckAsync(IReadOnlyList<SoakSample> samples)
    {
        var problems = new List<string>();
        int loaded = 0;
        foreach (Principal person in _people.Values)
        {
            loaded += (await Host.Workspaces.ListAsync(person)).Count(static workspace => workspace.IsLoaded);
        }

        if (loaded < _settings.Workspaces)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"Only {loaded} of {_settings.Workspaces} workspaces are in memory at the end."));
        }

        if (MostRuns < _settings.Runs)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"No more than {MostRuns} of {_settings.Runs} runs were seen at the same time."));
        }

        long most = samples.Count == 0 ? 0 : samples.Max(static sample => Math.Max(sample.WorkingSet, sample.AtWork));
        if (most > _settings.MemoryBytes)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"The working set was {most} bytes, more than the limit of {_settings.MemoryBytes}."));
        }

        return problems;
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _server.StopAsync();
        await _server.DisposeAsync();
        Directory.Delete(_data, recursive: true);
    }

    private void NoteRuns()
    {
        int runs = _server.Services.GetRequiredService<RunLimiter>().Runs;
        int most = MostRuns;
        while (runs > most)
        {
            most = Interlocked.CompareExchange(ref _mostRuns, runs, most);
        }
    }

    private async Task AddWorkspaceAsync(string person, string deck)
    {
        _ = _people.TryAdd(person, new Principal(person));
        using var content = new ByteArrayContent(await File.ReadAllBytesAsync(deck));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.presentationml.presentation");
        content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileNameStar = Path.GetFileName(deck) };
        JsonElement created = await CallAsync(person, HttpMethod.Post, "/api/v1/workspaces", content);
        string id = created.GetProperty("id").GetString()!;
        _free.Enqueue(new Desk(person, id, TextOf(deck)));
    }

    // The shape whose text the agent changes. The server keeps the IDs of the file, so that the reference is the same there.
    private static string TextOf(string deck)
    {
        using var presentation = Presentation.Load(deck);
        return ElementRef.Of(presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<VectorShape>().First(static shape => shape.TextBody is not null)).ToString();
    }

    private async Task<string> WorkAsync()
    {
        long round = Interlocked.Increment(ref _rounds);
        if (!_free.TryDequeue(out Desk? desk))
        {
            throw new InvalidOperationException("There are more workers than workspaces.");
        }

        try
        {
            await WorkAsync(desk, round);
            return "done";
        }
        finally
        {
            // A round that failed gives its workspace back too, or each later round would fail for want of one.
            _free.Enqueue(desk);
        }
    }

    private async Task WorkAsync(Desk desk, long round)
    {
        string address = "/api/v1/workspaces/" + desk.Workspace;
        JsonElement thread = await CallAsync(desk.Person, HttpMethod.Post, address + "/threads");
        string threadId = thread.GetProperty("id").GetString()!;
        using var end = new CancellationTokenSource();
        Task watching = round % 4 == 1 ? WatchSlowlyAsync(desk, address + "/events", end.Token) : Task.CompletedTask;
        await RunAsync(desk, threadId, "run-" + round.ToString(CultureInfo.InvariantCulture), goesAway: round % 5 == 2);

        // The run of a client that has gone ends soon after, and only then can the next one begin.
        using (var patience = new CancellationTokenSource(s_patience))
        {
            while ((await Host.GetStateAsync(_people[desk.Person], desk.Workspace, patience.Token)).Run is { IsActive: true })
            {
                await Task.Delay(20, patience.Token);
            }
        }

        await end.CancelAsync();
        await watching;
        _ = await CallAsync(desk.Person, HttpMethod.Delete, address + "/threads/" + threadId);
    }

    private async Task RunAsync(Desk desk, string thread, string run, bool goesAway)
    {
        string input = JsonSerializer.Serialize(
            new SoakRunInput(thread, run, new SoakEmpty(), [new SoakMessage("message-of-" + run, "user", ScriptedModel.Ask(desk.Shape, run))], [], [], new SoakEmpty()), SoakJsonContext.Default.SoakRunInput);
        using HttpResponseMessage response = await StartRunAsync(desk.Person, input);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException("A run was refused: " + await response.Content.ReadAsStringAsync());
        }

        NoteRuns();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync());
        bool isFinished = false;
        int lines = 0;
        while (await reader.ReadLineAsync() is { } line)
        {
            if (goesAway && ++lines == 12)
            {
                return;
            }

            // A run whose edit is refused changes nothing, and the load would be none on the deck, its history and its log.
            if (line.Contains("\"TOOL_CALL_RESULT\"", StringComparison.Ordinal))
            {
                if (!line.Contains("\\\"status\\\":\\\"applied\\\"", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("An edit was refused: " + line);
                }

                _ = Interlocked.Increment(ref _changes);
            }

            if (line.Contains("\"RUN_ERROR\"", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A run failed: " + line);
            }

            isFinished |= line.Contains("\"RUN_FINISHED\"", StringComparison.Ordinal);
        }

        if (!isFinished)
        {
            throw new InvalidOperationException("The stream of a run ended before the run.");
        }
    }

    // The server counts a run until its request has ended, which is a moment after the run when the client has gone. There are as many workers as runs, so the next run can meet that moment and is
    // refused; it asks again, as a client should. A run that the server never stops counting is refused for longer than the patience, and the round fails.
    private async Task<HttpResponseMessage> StartRunAsync(string person, string input)
    {
        long start = Stopwatch.GetTimestamp();
        while (true)
        {
            using HttpRequestMessage request = Request(person, HttpMethod.Post, "/agui", new StringContent(input, Encoding.UTF8, "application/json"));
            HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode != HttpStatusCode.TooManyRequests || Stopwatch.GetElapsedTime(start) > s_patience)
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(20);
        }
    }

    // It reads one line, waits, and reads the next.
    private async Task WatchSlowlyAsync(Desk desk, string address, CancellationToken cancellationToken)
    {
        try
        {
            using HttpRequestMessage request = Request(desk.Person, HttpMethod.Get, address);
            using HttpResponseMessage response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            _ = response.EnsureSuccessStatusCode();
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
            while (await reader.ReadLineAsync(cancellationToken) is { } line)
            {
                if (line.StartsWith("id: ", StringComparison.Ordinal))
                {
                    _ = Interlocked.Increment(ref _slowEvents);
                }

                await Task.Delay(200, cancellationToken);
            }
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested && exception is OperationCanceledException or IOException)
        {
            // The round is over.
        }
    }

    private async Task<JsonElement> CallAsync(string person, HttpMethod method, string address, HttpContent? content = null)
    {
        using HttpRequestMessage request = Request(person, method, address, content);
        using HttpResponseMessage response = await _client.SendAsync(request);
        string text = await response.Content.ReadAsStringAsync();
        return !response.IsSuccessStatusCode ? throw new InvalidOperationException(method + " " + address + " gave " + (int)response.StatusCode + ": " + text)
            : text.Length == 0 ? default : JsonElement.Parse(text);
    }

    private static HttpRequestMessage Request(string person, HttpMethod method, string address, HttpContent? content = null)
    {
        var request = new HttpRequestMessage(method, address) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person);
        return request;
    }

    /// <summary>A workspace, whose it is, and the shape whose text changes.</summary>
    private sealed record Desk(string Person, string Workspace, string Shape);

    /// <summary>Everybody's token is their name.</summary>
    private sealed class NamesAsTokens : ITokenAuthentication
    {
        public ValueTask<ServerIdentity?> AuthenticateAsync(string token, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult<ServerIdentity?>(new ServerIdentity(new Principal(token), [], null));
        }
    }
}
