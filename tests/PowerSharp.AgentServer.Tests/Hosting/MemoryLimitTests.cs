// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PowerSharp.Agents;
using PowerSharp.AgentServer.Composition;
using PowerSharp.AgentServer.Hosting;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Hosting;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-AGT-006")]
public sealed class MemoryLimitTests
{
    private const long Limit = 1000;

    [TestMethod]
    public async Task BelowTheMark_NothingIsCollectedOrUnloaded()
    {
        await using var process = new FakeProcess(Limit) { Used = 850, Idle = 5 };

        await process.Memory.CheckAsync(CancellationToken.None);

        Assert.AreEqual(5, process.Idle);
        Assert.AreEqual(0, process.Collections);
        Assert.IsFalse(process.Memory.IsFull);
    }

    [TestMethod]
    public async Task AboveTheMark_GarbageGoesBeforeAnyWorkspace()
    {
        await using var process = new FakeProcess(Limit) { Used = 1100, Garbage = 300, Idle = 5 };

        await process.Memory.CheckAsync(CancellationToken.None);

        Assert.AreEqual(5, process.Idle);
        Assert.AreEqual(1, process.Collections);
        Assert.IsFalse(process.Memory.IsFull);
    }

    [TestMethod]
    public async Task AboveTheMark_UnloadsIdleWorkspacesUntilThereIsRoom()
    {
        await using var process = new FakeProcess(Limit) { Used = 1100, Idle = 100 };

        await process.Memory.CheckAsync(CancellationToken.None);

        // Each workspace has 10 bytes here, and the memory is measured after every eighth.
        Assert.AreEqual(100 - 32, process.Idle);
        Assert.AreEqual(780, process.Used);
        Assert.IsFalse(process.Memory.IsFull);
    }

    [TestMethod]
    public async Task NothingIdle_IsFullUntilThereIsRoom_AndCollectsOnlyNowAndThen()
    {
        await using var process = new FakeProcess(Limit) { Used = 1100, Idle = 2 };

        await process.Memory.CheckAsync(CancellationToken.None);
        Assert.IsTrue(process.Memory.IsFull);
        Assert.AreEqual(0, process.Idle);
        int collections = process.Collections;
        await process.Memory.CheckAsync(CancellationToken.None);
        Assert.AreEqual(collections, process.Collections);

        process.Used = 900;
        await process.Memory.CheckAsync(CancellationToken.None);
        Assert.IsFalse(process.Memory.IsFull);
    }

    [TestMethod]
    public async Task Clock_LooksEachSecond_UntilItIsDisposed()
    {
        await using var process = new FakeProcess(Limit) { Used = 1100, Idle = 0 };

        process.Clock.Advance(TimeSpan.FromSeconds(1));
        await TestWait.UntilAsync(() => process.Memory.IsFull);

        await process.Memory.DisposeAsync();
        process.Used = 0;
        process.Clock.Advance(TimeSpan.FromSeconds(5));
        Assert.IsTrue(process.Memory.IsFull);
    }

    [TestMethod]
    public async Task Server_NearTheLimit_UnloadsTheIdleWorkspaceAndKeepsTheOnesInUse()
    {
        long used = 0;
        await using TestServer server = await TestServer.StartAsync(services: collection => Replace(collection, _ => Volatile.Read(ref used)));
        string idle = await server.CreateWorkspaceAsync();
        _ = await server.AddSlideAsync(idle, "Kept");
        string watched = await server.CreateWorkspaceAsync();
        using EventStreamClient events = await EventStreamClient.OpenAsync(server, watched);
        MemoryLimit memory = server.Http.Services.GetRequiredService<MemoryLimit>();

        Volatile.Write(ref used, Limit + 1);
        await memory.CheckAsync(CancellationToken.None);

        Assert.IsFalse((await server.Host.Workspaces.GetAsync(new Principal("ann"), idle)).IsLoaded);
        Assert.IsTrue((await server.Host.Workspaces.GetAsync(new Principal("ann"), watched)).IsLoaded);
        Assert.IsTrue(memory.IsFull);
        Assert.Contains("Kept", (await server.StateAsync(idle)).GetRawText());
    }

    [TestMethod]
    public async Task Server_WithoutRoom_StartsNoRunButAnswersEverythingElse()
    {
        long used = 0;
        await using TestServer server = await TestServer.StartAsync(
            new ChatScript().Respond("Done.").CreateClient(), services: collection => Replace(collection, _ => Volatile.Read(ref used)));
        string workspace = await server.CreateWorkspaceAsync();
        string thread = await server.CreateThreadAsync(workspace);
        MemoryLimit memory = server.Http.Services.GetRequiredService<MemoryLimit>();
        Volatile.Write(ref used, Limit + 1);
        await memory.CheckAsync(CancellationToken.None);

        using (HttpResponseMessage refused = await server.StartRunAsync(thread))
        {
            _ = await TestServer.ProblemAsync(refused, HttpStatusCode.ServiceUnavailable);
            Assert.IsNotNull(refused.Headers.RetryAfter?.Delta);
        }

        _ = await server.StateAsync(workspace);
        Volatile.Write(ref used, 0);
        await memory.CheckAsync(CancellationToken.None);
        using HttpResponseMessage run = await server.StartRunAsync(thread);
        Assert.AreEqual(HttpStatusCode.OK, run.StatusCode);
        _ = await run.Content.ReadAsStringAsync();
    }

    private static void Replace(IServiceCollection services, Func<bool, long> measure)
    {
        _ = services.Replace(ServiceDescriptor.Singleton(provider => new MemoryLimit(
            Limit, measure, provider.GetRequiredService<HostComposition>().Host.UnloadIdleWorkspaceAsync, provider.GetRequiredService<TimeProvider>(), new LineLog().CreateLogger("PowerSharp"))));
    }

    /// <summary>A process whose memory is a number, with idle workspaces of ten bytes.</summary>
    private sealed class FakeProcess : IAsyncDisposable
    {
        internal FakeProcess(long limit)
        {
            Memory = new MemoryLimit(limit, Measure, Unload, Clock, new LineLog().CreateLogger("PowerSharp"));
        }

        internal TestClock Clock { get; } = new();

        internal MemoryLimit Memory { get; }

        internal long Used { get; set; }

        internal long Garbage { get; set; }

        internal int Idle { get; set; }

        internal int Collections { get; private set; }

        public ValueTask DisposeAsync()
        {
            return Memory.DisposeAsync();
        }

        private long Measure(bool collect)
        {
            if (collect)
            {
                Collections++;
                Used -= Garbage;
                Garbage = 0;
            }

            return Used;
        }

        private ValueTask<bool> Unload(CancellationToken cancellationToken)
        {
            if (Idle == 0)
            {
                return ValueTask.FromResult(false);
            }

            Idle--;
            Garbage += 10;
            return ValueTask.FromResult(true);
        }
    }
}
