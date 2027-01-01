// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Limits;

/// <summary>
/// Tests of <see cref="BudgetedBufferPool"/> and <see cref="RentedBuffer{T}"/> (T05.02.06, FR-DIA-163): charging and releasing
/// <c>MemoryBudgetBytes</c>, budget exhaustion, release on dispose, the report of outstanding rentals with their allocation stacks, and
/// concurrent rentals.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-163")]
public sealed class BufferPoolTests
{
    private const long MiB = 1024 * 1024;

    private static (ResourceBudget Budget, CollectingDiagnosticsSink Sink) Create(long memoryBudgetBytes = 64 * MiB)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MemoryBudgetBytes = memoryBudgetBytes };
        return (new ResourceBudget(limits, new DiagnosticsReporter(sink), CancellationToken.None), sink);
    }

    // ---- Renting and returning ----

    [TestMethod]
    public void Rent_ChargesTheLengthOfTheArrayAndDisposeReleasesIt()
    {
        (ResourceBudget budget, _) = Create();

        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(100);

        Assert.AreEqual(100, buffer.Length);
        Assert.IsGreaterThanOrEqualTo(100, buffer.Array.Length);
        Assert.AreEqual(buffer.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(buffer.Array.Length, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);

        buffer.Dispose();

        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.IsTrue(buffer.IsReturned);
    }

    [TestMethod]
    public void Rent_ChargesBytesNotElements()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<long> buffer = budget.Buffers.Rent<long>(1000);

        Assert.AreEqual(buffer.Array.Length * 8L, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Rent_SpanAndMemoryCoverTheRequestedLength()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<int> buffer = budget.Buffers.Rent<int>(10);
        buffer.Span.Fill(7);

        Assert.AreEqual(10, buffer.Span.Length);
        Assert.AreEqual(10, buffer.Memory.Length);
        Assert.AreEqual(7, buffer.Array[9]);
        Assert.AreEqual(7, buffer.Memory.Span[9]);
    }

    // The shared pool keeps what it is given for the life of the process, so a large array must not go there.
    [TestMethod]
    [DoNotParallelize]
    public void Rent_ALargeArray_HasItsExactLengthAndIsNotKeptAlive()
    {
        (ResourceBudget budget, _) = Create();
        int length = BudgetedBufferPool.MaxSharedBytes + 1;

        WeakReference array = RentAndReturn(budget, length);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.IsFalse(array.IsAlive);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // A page that draws a large tile several times would otherwise hold one array of each time until the next collection.
    [TestMethod]
    [DoNotParallelize]
    public void Rent_ALargeArrayAfterOneOfItsLength_TakesThatOneAgain()
    {
        (ResourceBudget budget, _) = Create();
        const int Length = BudgetedBufferPool.MaxSharedBytes + 7;
        byte[] first;
        using (RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(Length))
        {
            first = buffer.Array;
        }

        using RentedBuffer<byte> larger = budget.Buffers.Rent<byte>(Length + 1);
        using RentedBuffer<byte> again = budget.Buffers.Rent<byte>(Length - 5);
        using RentedBuffer<byte> atTheSameTime = budget.Buffers.Rent<byte>(Length - 5);

        Assert.AreNotSame(first, larger.Array);
        Assert.AreSame(first, again.Array);
        Assert.AreNotSame(first, atTheSameTime.Array);
        Assert.AreEqual(larger.Array.Length + again.Array.Length + atTheSameTime.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // The store of large arrays has one limit for the process, however many operations return arrays at the same time (NFR-NFR-123).
    [TestMethod]
    [DoNotParallelize]
    public void Rent_ManyLargeArrays_KeepsOnlyAFewOfThemForTheNextOperation()
    {
        (ResourceBudget budget, _) = Create();
        const int Length = 3 * 1024 * 1024;
        RentedBuffer<byte>[] buffers = [.. Enumerable.Range(0, 12).Select(_ => budget.Buffers.Rent<byte>(Length))];
        byte[][] arrays = [.. buffers.Select(static buffer => buffer.Array)];
        Assert.HasCount(12, arrays.Distinct().ToArray());

        foreach (RentedBuffer<byte> buffer in buffers)
        {
            buffer.Dispose();
        }

        Assert.IsLessThanOrEqualTo(LargeArrayStore.MaxIdleBytes, LargeArrayStore.IdleBytes);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        using RentedBuffer<byte> next = budget.Buffers.Rent<byte>(Length);
        Assert.Contains(next.Array, arrays);
        Assert.AreEqual(4 * 1024 * 1024, next.Array.Length);
    }

    // Arrays of a size that was in use before must not keep out those that are in use now.
    [TestMethod]
    [DoNotParallelize]
    public void Return_ToAFullStore_DropsTheArrayThatWaitedLongest()
    {
        (ResourceBudget budget, _) = Create();
        ForgetOtherArrays(budget);

        int[] array;
        using (RentedBuffer<int> first = budget.Buffers.Rent<int>(2 * 1024 * 1024))
        {
            array = first.Array;
        }

        using RentedBuffer<int> next = budget.Buffers.Rent<int>(2 * 1024 * 1024);

        Assert.AreSame(array, next.Array);
        Assert.AreEqual(LargeArrayStore.MaxIdleBytes - (8 * 1024 * 1024), LargeArrayStore.IdleBytes);
    }

    // The surfaces of a page fill the store. The small arrays that the next page needs again must survive that.
    [TestMethod]
    [DoNotParallelize]
    public void Return_OfManySurfaces_KeepsTheSmallArray()
    {
        (ResourceBudget budget, _) = Create();
        byte[] small;
        using (RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(1024 * 1024))
        {
            small = buffer.Array;
        }

        for (int page = 0; page < 5; page++)
        {
            RentedBuffer<byte>[] surfaces = [.. Enumerable.Range(0, 3).Select(_ => budget.Buffers.Rent<byte>(16 * 1024 * 1024))];
            foreach (RentedBuffer<byte> surface in surfaces)
            {
                surface.Dispose();
            }
        }

        using RentedBuffer<byte> next = budget.Buffers.Rent<byte>(1024 * 1024);

        Assert.AreSame(small, next.Array);
    }

    // A larger array of an earlier operation leaves no room for all surfaces of a page. It has to go, not a surface at every page.
    [TestMethod]
    [DoNotParallelize]
    public void Rent_OfTheSameSurfacesForEveryPage_AllocatesNone_WhateverWaitedBefore()
    {
        (ResourceBudget budget, _) = Create();
        ForgetOtherArrays(budget);
        budget.Buffers.Rent<byte>(16 * 1024 * 1024).Dispose();
        byte[][] first = Page();
        first = [.. first.Concat(Page())];

        for (int page = 0; page < 5; page++)
        {
            Assert.IsEmpty(Page().Except(first));
        }

        byte[][] Page()
        {
            RentedBuffer<byte>[] surfaces = [.. Enumerable.Range(0, 3).Select(_ => budget.Buffers.Rent<byte>(8 * 1024 * 1024))];
            byte[][] arrays = [.. surfaces.Select(static surface => surface.Array)];
            foreach (RentedBuffer<byte> surface in surfaces)
            {
                surface.Dispose();
            }

            return arrays;
        }
    }

    // Eight arrays of 4 MiB that come back again and again: whatever waited before is dropped, and the store holds these eight.
    private static void ForgetOtherArrays(ResourceBudget budget)
    {
        for (int round = 0; round < 16; round++)
        {
            RentedBuffer<byte>[] all = [.. Enumerable.Range(0, 8).Select(_ => budget.Buffers.Rent<byte>(4 * 1024 * 1024))];
            foreach (RentedBuffer<byte> buffer in all)
            {
                buffer.Dispose();
            }
        }
    }

    // What does not fit goes to the garbage collector, and comes from there again as long as it is not collected.
    [TestMethod]
    [DoNotParallelize]
    public void Rent_AfterAnArrayWasDropped_TakesItUntilItIsCollected()
    {
        (ResourceBudget budget, _) = Create();
        int count = (int)(LargeArrayStore.MaxIdleBytes / (4 * 1024 * 1024)) + 2;
        long allocated = 0;
        for (int round = 0; round < 3; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            RentedBuffer<byte>[] all = [.. Enumerable.Range(0, count).Select(_ => budget.Buffers.Rent<byte>(4 * 1024 * 1024))];
            Assert.HasCount(count, all.Select(static buffer => buffer.Array).Distinct().ToArray());
            foreach (RentedBuffer<byte> buffer in all)
            {
                buffer.Dispose();
            }

            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            if (allocated < 1024 * 1024)
            {
                break;
            }
        }

        Assert.IsLessThan(1024 * 1024, allocated, "No round without a collection between its arrays took all of them again.");
    }

    // An array that nobody asks for any more makes room after some time, however small it is.
    [TestMethod]
    [DoNotParallelize]
    public void Return_AfterManyOthers_DropsAnArrayThatNobodyAskedFor()
    {
        (ResourceBudget budget, _) = Create();
        budget.Buffers.Rent<ushort>(1024 * 1024).Dispose();

        ForgetOtherArrays(budget);

        Assert.AreEqual(LargeArrayStore.MaxIdleBytes, LargeArrayStore.IdleBytes);
    }

    // 700 KiB are not large, but the array for them is, because lengths are rounded up to a power of two.
    [TestMethod]
    [DoNotParallelize]
    [DataRow(700 * 1024)]
    [DataRow((512 * 1024) + 1)]
    [DataRow(512 * 1024)]
    [DataRow(1024 * 1024)]
    public void Rent_AfterTheReturnOfTheSameLength_AllocatesNoArray(int length)
    {
        (ResourceBudget budget, _) = Create();
        budget.Buffers.Rent<byte>(length).Dispose();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10; i++)
        {
            budget.Buffers.Rent<byte>(length).Dispose();
        }

        Assert.IsLessThan(length, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    [DoNotParallelize]
    public void Rent_AClearedLargeArray_HasNoContentOfTheOperationBefore()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(LargeArrayStore.MinBytes, clearOnReturn: true);
        byte[] array = buffer.Array;
        array.AsSpan().Fill(1);

        buffer.Dispose();

        Assert.IsFalse(array.AsSpan().ContainsAnyExcept((byte)0));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference RentAndReturn(ResourceBudget budget, int length)
    {
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(length);
        Assert.AreEqual(length, buffer.Array.Length);
        Assert.AreEqual(length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        var array = new WeakReference(buffer.Array);
        buffer.Dispose();
        return array;
    }

    [TestMethod]
    public void Rent_ZeroLength_ChargesNothing()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(0);

        Assert.AreEqual(0, buffer.Length);
        Assert.AreEqual(0, buffer.Span.Length);
        Assert.AreEqual(buffer.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Rent_NegativeLength_Throws()
    {
        (ResourceBudget budget, _) = Create();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => budget.Buffers.Rent<byte>(-1));
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Dispose_Twice_ReleasesOnce()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> first = budget.Buffers.Rent<byte>(1000);
        using RentedBuffer<byte> second = budget.Buffers.Rent<byte>(1000);
        long secondBytes = second.Array.Length;

        first.Dispose();
        first.Dispose();

        Assert.AreEqual(secondBytes, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Dispose_FromManyThreads_ReturnsTheArrayOnce()
    {
        (ResourceBudget budget, _) = Create();
        using RentedBuffer<byte> keep = budget.Buffers.Rent<byte>(1000);
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(1000);

        Parallel.For(0, 32, _ => buffer.Dispose());

        Assert.AreEqual(keep.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Members_AfterDispose_ThrowObjectDisposedException()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(10);
        buffer.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => buffer.Array.GetType());
        Assert.ThrowsExactly<ObjectDisposedException>(() => buffer.Memory.GetType());
        Assert.ThrowsExactly<ObjectDisposedException>(() => _ = buffer.Span.Length);
        Assert.AreEqual(10, buffer.Length);
    }

    [TestMethod]
    public void Dispose_WithClearOnReturn_ClearsTheArray()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64, clearOnReturn: true);
        byte[] array = buffer.Array;
        array.AsSpan().Fill(0xAB);

        buffer.Dispose();

        Assert.IsTrue(array.All(static value => value == 0));
    }

    [TestMethod]
    public void Rent_ReferenceType_IsTracked()
    {
        (ResourceBudget budget, _) = Create();

        using RentedBuffer<string> buffer = budget.Buffers.Rent<string>(10);

        Assert.AreEqual(buffer.Array.Length * IntPtr.Size, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual("System.String", budget.Buffers.GetOutstanding()[0].ElementType);
    }

    // ---- Budget exhaustion ----

    [TestMethod]
    public void Rent_ExactlyTheBudget_Succeeds()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(MiB);

        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(1_000_000);

        Assert.AreEqual(MiB, buffer.Array.Length);
        Assert.AreEqual(MiB, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Rent_OneByteBeyondTheBudget_ReportsPs0511AndChangesNothing()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(MiB);
        using RentedBuffer<byte> held = budget.Buffers.Rent<byte>(1_000_000);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(1));

        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(LimitIds.MemoryBudgetBytes, thrown.LimitId);
        Assert.AreEqual(MiB, thrown.ConfiguredValue);
        Assert.AreEqual(MiB + 1, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(MiB, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Rent_RequestLargerThanTheBudget_FailsBeforeTheArrayIsRented()
    {
        (ResourceBudget budget, _) = Create(MiB);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => budget.Buffers.Rent<byte>(int.MaxValue / 2));

        Assert.AreEqual(int.MaxValue / 2, thrown.ObservedValue);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Rent_WhenTheProcessHasNoRoom_IsTheLimitWithTheBytesThatItHeld()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(16 * MiB);
        using RentedBuffer<byte> held = budget.Buffers.Rent<byte>(4096);
        budget.Buffers.Allocating = AllocateMoreThanAnyProcessHas;

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(8192));

        Assert.AreEqual("PS0511", thrown.Code.Value);
        Assert.AreEqual(LimitIds.MemoryBudgetBytes, thrown.LimitId);
        Assert.AreEqual(4096, thrown.ConfiguredValue);
        Assert.AreEqual(4096 + 8192, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(4096, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(1, budget.Buffers.OutstandingCount);
    }

    [TestMethod]
    public void Rent_WhenTheProcessHasRoomAfterACollection_GivesTheArray()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(16 * MiB);
        int attempts = 0;
        budget.Buffers.Allocating = () =>
        {
            if (attempts++ == 0)
            {
                AllocateMoreThanAnyProcessHas();
            }
        };

        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(8192);

        Assert.AreEqual(8192, buffer.Length);
        Assert.AreEqual(2, attempts);
        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(8192, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Rent_RequestFitsButTheRoundedUpArrayDoesNot_ReleasesEverything()
    {
        // 100 bytes fit into a 100-byte budget, but the pool hands out a 128-byte array.
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(100);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(100));

        Assert.AreEqual(100, thrown.ConfiguredValue);
        Assert.IsGreaterThan(100, thrown.ObservedValue);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
    }

    [TestMethod]
    public void Rent_AfterDispose_TheBudgetIsAvailableAgain()
    {
        (ResourceBudget budget, _) = Create(MiB);
        RentedBuffer<byte> first = budget.Buffers.Rent<byte>(1_000_000);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => budget.Buffers.Rent<byte>(1_000_000));

        first.Dispose();

        using RentedBuffer<byte> second = budget.Buffers.Rent<byte>(1_000_000);
        Assert.AreEqual(MiB, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // ---- The pool of the budget ----

    [TestMethod]
    public void Buffers_IsOnePoolPerBudget()
    {
        (ResourceBudget first, _) = Create();
        (ResourceBudget second, _) = Create();

        BudgetedBufferPool pool = first.Buffers;

        Assert.AreSame(pool, first.Buffers);
        Assert.AreNotSame(first.Buffers, second.Buffers);
    }

    [TestMethod]
    public void Buffers_FromManyThreads_IsOnePool()
    {
        (ResourceBudget budget, _) = Create();
        var seen = new BudgetedBufferPool[32];

        Parallel.For(0, seen.Length, index => seen[index] = budget.Buffers);

        Assert.IsTrue(seen.All(pool => ReferenceEquals(pool, seen[0])));
    }

    [TestMethod]
    [Requirement("FR-DIA-167")]
    public void Buffers_NestedOperationSharingTheBudget_ChargesTheOuterBudget()
    {
        (ResourceBudget outer, _) = Create();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var nested = ResourceBudget.ForNested(outer, ResourceLimits.Untrusted, reporter, CancellationToken.None);

        using RentedBuffer<byte> buffer = nested.Buffers.Rent<byte>(1000);

        Assert.AreEqual(buffer.Array.Length, outer.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    [TestMethod]
    public void Constructor_NullBudget_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new BudgetedBufferPool(null!));
    }

    // ---- Leak report ----

    [TestMethod]
    public void GetOutstanding_ListsUnreturnedBuffersInRentalOrderWithTheirStack()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new BudgetedBufferPool(budget, captureAllocationStacks: true);
        RentedBuffer<byte> first = pool.Rent<byte>(10);
        RentedBuffer<int> second = pool.Rent<int>(10);
        RentedBuffer<byte> returned = pool.Rent<byte>(10);
        returned.Dispose();

        IReadOnlyList<OutstandingBuffer> outstanding = pool.GetOutstanding();

        Assert.IsTrue(pool.CapturesAllocationStacks);
        Assert.HasCount(2, outstanding);
        Assert.AreEqual("System.Byte", outstanding[0].ElementType);
        Assert.AreEqual(first.Array.Length, outstanding[0].Bytes);
        Assert.AreEqual("System.Int32", outstanding[1].ElementType);
        Assert.AreEqual(second.Array.Length * 4L, outstanding[1].Bytes);
        Assert.IsNotNull(outstanding[0].AllocationStack);
        Assert.Contains(nameof(GetOutstanding_ListsUnreturnedBuffersInRentalOrderWithTheirStack), outstanding[0].AllocationStack!, StringComparison.Ordinal);
        Assert.IsFalse(outstanding[0].AllocationStack!.Contains("BudgetedBufferPool.Rent", StringComparison.Ordinal), "The stack starts at the caller of Rent.");
    }

    [TestMethod]
    public void GetOutstanding_WithoutStackCapture_HasNoStack()
    {
        (ResourceBudget budget, _) = Create();
        var pool = new BudgetedBufferPool(budget, captureAllocationStacks: false);
        using RentedBuffer<byte> buffer = pool.Rent<byte>(10);

        OutstandingBuffer entry = pool.GetOutstanding().Single();

        Assert.IsFalse(pool.CapturesAllocationStacks);
        Assert.IsNull(entry.AllocationStack);
    }

    [TestMethod]
    public void GetOutstanding_BuildDefault_CapturesStacksInDebugBuildsOnly()
    {
        (ResourceBudget budget, _) = Create();
        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(10);

#if DEBUG
        Assert.IsTrue(budget.Buffers.CapturesAllocationStacks);
        Assert.IsNotNull(budget.Buffers.GetOutstanding().Single().AllocationStack);
#else
        Assert.IsFalse(budget.Buffers.CapturesAllocationStacks);
        Assert.IsNull(budget.Buffers.GetOutstanding().Single().AllocationStack);
#endif
    }

    [TestMethod]
    public void GetOutstanding_AllReturned_IsEmpty()
    {
        (ResourceBudget budget, _) = Create();
        budget.Buffers.Rent<byte>(10).Dispose();

        Assert.IsEmpty(budget.Buffers.GetOutstanding());
    }

    [TestMethod]
    public void ReturnOutstanding_ReturnsEveryBufferAndReleasesTheBudget()
    {
        (ResourceBudget budget, _) = Create();
        RentedBuffer<byte> first = budget.Buffers.Rent<byte>(1000);
        RentedBuffer<int> second = budget.Buffers.Rent<int>(1000);
        RentedBuffer<byte> third = budget.Buffers.Rent<byte>(1000);
        third.Dispose();

        int returned = budget.Buffers.ReturnOutstanding();

        Assert.AreEqual(2, returned);
        Assert.IsTrue(first.IsReturned);
        Assert.IsTrue(second.IsReturned);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, budget.Buffers.ReturnOutstanding());

        // Disposing the owners afterwards is harmless and does not release twice.
        using RentedBuffer<byte> other = budget.Buffers.Rent<byte>(1000);
        first.Dispose();
        second.Dispose();
        Assert.AreEqual(other.Array.Length, budget.GetCharged(LimitIds.MemoryBudgetBytes));
    }

    // ---- Concurrency ----

    [TestMethod]
    public void Rent_ManyThreadsWithEnoughBudget_ChargesAndReleasesBalance()
    {
        (ResourceBudget budget, CollectingDiagnosticsSink sink) = Create(1024 * MiB);
        const int Threads = 16;
        const int Rounds = 200;
        using var start = new Barrier(Threads);

        Task[] tasks = [.. Enumerable.Range(0, Threads).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                for (int round = 0; round < Rounds; round++)
                {
                    using RentedBuffer<byte> a = budget.Buffers.Rent<byte>(1000 + round);
                    using RentedBuffer<int> b = budget.Buffers.Rent<int>(100);
                    a.Span.Fill(1);
                    b.Span.Fill(2);
                }
            },
            TaskCreationOptions.LongRunning))];
        Task.WaitAll(tasks);

        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingBytes);
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    public void Rent_ManyThreadsWithATightBudget_NeverHoldsMoreThanTheBudget()
    {
        // Each rental is 64 KiB; the budget holds four of them at the same time.
        const long Budget = 4 * 64 * 1024;
        (ResourceBudget budget, _) = Create(Budget);
        const int Threads = 16;
        const int Rounds = 200;
        using var start = new Barrier(Threads);
        long peak = 0;
        int failures = 0;
        int successes = 0;

        Task[] tasks = [.. Enumerable.Range(0, Threads).Select(_ => Task.Factory.StartNew(
            () =>
            {
                start.SignalAndWait();
                for (int round = 0; round < Rounds; round++)
                {
                    try
                    {
                        using RentedBuffer<byte> buffer = budget.Buffers.Rent<byte>(64 * 1024);
                        long held = budget.GetCharged(LimitIds.MemoryBudgetBytes);
                        long seen;
                        do
                        {
                            seen = Interlocked.Read(ref peak);
                        }
                        while (held > seen && Interlocked.CompareExchange(ref peak, held, seen) != seen);

                        _ = Interlocked.Increment(ref successes);
                    }
                    catch (ResourceLimitExceededException)
                    {
                        _ = Interlocked.Increment(ref failures);
                    }
                }
            },
            TaskCreationOptions.LongRunning))];
        Task.WaitAll(tasks);

        Assert.IsLessThanOrEqualTo(Budget, peak);
        Assert.AreEqual(Threads * Rounds, successes + failures);
        Assert.IsGreaterThan(0, successes);
        Assert.AreEqual(0, budget.GetCharged(LimitIds.MemoryBudgetBytes));
        Assert.AreEqual(0, budget.Buffers.OutstandingCount);
    }

    // One element more than an array can have: the runtime refuses it with the exception of a process without room.
    private static void AllocateMoreThanAnyProcessHas()
    {
        _ = GC.AllocateUninitializedArray<long>(int.MaxValue);
    }
}
