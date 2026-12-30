// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Rendering.Native.Interop;
using PowerSharp.Rendering.Native.Rendering;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Native.Tests.Rendering;

[TestClass]
[TestCategory(TestCategories.Unit)]
[DoNotParallelize] // ContextPoolTests sets an AppContext switch, which holds for the process.
[Requirement("FR-NAT-031")]
public sealed class IdleContextsTests
{
    [TestMethod]
    public void CreateContext_AfterTheSameOptions_GivesTheIdleContext()
    {
        var store = new Store();
        var idle = new IdleContexts(store);

        nint first = Create(idle, 1);
        idle.DestroyContext(first);

        Assert.IsEmpty(store.Destroyed);
        Assert.AreEqual(first, Create(idle, 1));
        Assert.AreNotEqual(first, Create(idle, 1), "The context is in use.");
        Assert.AreEqual(2, store.Created);
        GC.KeepAlive(idle);
    }

    [TestMethod]
    public void CreateContext_AnyOtherOption_MakesAContext()
    {
        var store = new Store();
        var idle = new IdleContexts(store);
        PsContextOptions[] others =
        [
            new() { MaxThreads = 1 },
            new() { MaxPixels = 1 },
            new() { MaxLayerDepth = 1 },
            new() { MaxLayerPixels = 1 },
            new() { MaxIslandPixels = 1 },
            new() { MemoryBudgetBytes = 1 },
            new() { MaxEffectRadiusPx = 1 },
            new() { SimdOverride = 1 },
            new() { MaxDisplayListCommands = 1 },
            new() { MaxDisplayListPathPoints = 1 },
            new() { MaxDisplayListResourcesPerKind = 1 },
            new() { MaxSubListDepth = 1 },
        ];

        // The binding fills the size of the struct in at the call.
        Assert.HasCount(typeof(PsContextOptions).GetFields().Length - 1, others);
        foreach (PsContextOptions other in others)
        {
            _ = idle.CreateContext(default, out nint plain);
            idle.DestroyContext(plain);
            int before = store.Created;
            _ = idle.CreateContext(other, out _);
            Assert.AreEqual(before + 1, store.Created);
        }

        GC.KeepAlive(idle);
    }

    [TestMethod]
    public void DestroyContext_MoreThanTheMost_DestroysTheOldest()
    {
        var store = new Store();
        var idle = new IdleContexts(store);
        nint[] contexts = [.. Enumerable.Range(0, IdleContexts.MaxIdle + 1).Select(_ => Create(idle, 1))];

        Array.ForEach(contexts, idle.DestroyContext);

        CollectionAssert.AreEqual(new[] { contexts[0] }, store.Destroyed);
        GC.KeepAlive(idle);
    }

    [TestMethod]
    public void DestroyContext_AfterAFailedCall_DestroysTheContext()
    {
        var store = new Store();
        var idle = new IdleContexts(store);
        nint context = Create(idle, 1);

        idle.Forget(context);
        idle.DestroyContext(context);

        CollectionAssert.AreEqual(new[] { context }, store.Destroyed);
        Assert.AreNotEqual(context, Create(idle, 1));
        GC.KeepAlive(idle);
    }

    [TestMethod]
    public void Collection_DestroysTheIdleContextsOnce()
    {
        var store = new Store();
        LeaveOneIdle(store);

        for (int i = 0; i < 10 && store.Destroyed.Count == 0; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        Assert.HasCount(1, store.Destroyed);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LeaveOneIdle(Store store)
    {
        var idle = new IdleContexts(store);
        idle.DestroyContext(Create(idle, 1));
    }

    private static nint Create(IdleContexts idle, uint threads)
    {
        Assert.AreEqual(PsStatus.Ok, idle.CreateContext(new PsContextOptions { MaxThreads = threads }, out nint context));
        return context;
    }

    private sealed class Store : INativeContextStore
    {
        public int Created { get; private set; }

        public List<nint> Destroyed { get; } = [];

        public PsStatus CreateContext(PsContextOptions options, out nint context)
        {
            context = ++Created;
            return PsStatus.Ok;
        }

        public void DestroyContext(nint context)
        {
            Destroyed.Add(context);
        }
    }
}
