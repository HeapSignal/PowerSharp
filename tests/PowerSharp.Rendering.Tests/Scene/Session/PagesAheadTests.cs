// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Session;

/// <summary>Results that are made ahead on several threads: their order, the limits of how many there are, failures, and what is released (FR-SCN-470, NFR-SCN-002, NFR-NFR-121).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PagesAheadTests
{
    private const int Count = 60;

    [TestMethod]
    [Requirement("FR-SCN-470")]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 9)]
    [DataRow(4, 100)]
    public void Take_GivesAllInOrder_WithinTheDegreeAndTheWindow(int degree, int window)
    {
        int running = 0;
        int mostRunning = 0;
        int taken = 0;
        int farthest = 0;
        using var ahead = new PagesAhead<int>(
            Count,
            degree,
            window,
            index =>
            {
                Raise(ref mostRunning, Interlocked.Increment(ref running));
                Raise(ref farthest, index - Volatile.Read(ref taken));
                Thread.Sleep(index % 7 == 0 ? 3 : 0);
                _ = Interlocked.Decrement(ref running);
                return index * 3;
            },
            null,
            CancellationToken.None);

        for (int i = 0; i < Count; i++)
        {
            Assert.AreEqual(i * 3, ahead.Take(i));
            Volatile.Write(ref taken, i + 1);
        }

        Assert.IsLessThanOrEqualTo(degree, mostRunning);

        // The count here is one behind that of the class for a moment.
        Assert.IsLessThanOrEqualTo(window, farthest);
    }

    // A slow first page kept all threads waiting when no more pages than threads could be ahead.
    [TestMethod]
    [Requirement("NFR-SCN-002")]
    public void Take_WhileTheFirstIsSlow_LetsTheOthersGoOnToTheEndOfTheWindow()
    {
        using var others = new CountdownEvent(7);
        bool isReached = false;
        using var ahead = new PagesAhead<int>(
            20,
            2,
            8,
            index =>
            {
                if (index == 0)
                {
                    isReached = others.Wait(TimeSpan.FromSeconds(8));
                }
                else if (index < 8)
                {
                    _ = others.Signal();
                }

                return index;
            },
            null,
            CancellationToken.None);

        Assert.AreEqual(0, ahead.Take(0));

        Assert.IsTrue(isReached);
    }

    [TestMethod]
    public void Take_ThrowsTheFailureOfTheFirstThatHasOne_AndTheRestIsReleasedOnce()
    {
        var released = new List<int>();
        var made = new List<int>();
        var ahead = new PagesAhead<int>(
            Count,
            4,
            16,
            index =>
            {
                if (index is 5 or 7)
                {
                    throw new InvalidDataException(FormattableString.Invariant($"{index}"));
                }

                lock (made)
                {
                    made.Add(index);
                }

                return index;
            },
            released.Add,
            CancellationToken.None);
        for (int i = 0; i < 5; i++)
        {
            Assert.AreEqual(i, ahead.Take(i));
        }

        InvalidDataException failure = Assert.ThrowsExactly<InvalidDataException>(() => ahead.Take(5));
        ahead.Dispose();
        ahead.Dispose();

        Assert.AreEqual("5", failure.Message);
        CollectionAssert.AreEqual(made.Where(static index => index > 5).Order().ToArray(), released);
    }

    [TestMethod]
    public void RunFiles_WhenAPageFails_DeliversThoseBeforeIt_AsSequentialRenderingDoes()
    {
        foreach (int degree in (int[])[1, 4])
        {
            var delivered = new List<int>();
            InvalidDataException failure = Assert.ThrowsExactly<InvalidDataException>(() => PageScheduler.RunFiles(
                12,
                degree,
                static page => page is 3 or 4 ? throw new InvalidDataException(FormattableString.Invariant($"{page}")) : page,
                (page, _) => delivered.Add(page),
                null,
                CancellationToken.None));

            Assert.AreEqual("3", failure.Message);
            CollectionAssert.AreEqual((int[])[0, 1, 2], delivered);
        }
    }

    [TestMethod]
    public void RunFiles_WhenCancelledOrWhenTheWriterFails_ReleasesWhatWasNotDelivered()
    {
        using var source = new CancellationTokenSource();
        int made = 0;
        int delivered = 0;
        int released = 0;
        Func<int, int> render = page =>
        {
            _ = Interlocked.Increment(ref made);
            return page;
        };

        _ = Assert.Throws<OperationCanceledException>(() => PageScheduler.RunFiles(
            20,
            3,
            render,
            (_, _) =>
            {
                delivered++;
                source.Cancel();
            },
            _ => released++,
            source.Token));
        Assert.AreEqual(1, delivered);
        Assert.AreEqual(made, delivered + released);

        (made, delivered, released) = (0, 0, 0);
        _ = Assert.ThrowsExactly<IOException>(() => PageScheduler.RunFiles(
            20,
            3,
            render,
            (page, _) =>
            {
                delivered++;
                if (page == 2)
                {
                    throw new IOException();
                }
            },
            _ => released++,
            CancellationToken.None));
        Assert.AreEqual(3, delivered);
        Assert.AreEqual(made, delivered + released);
    }

    private static void Raise(ref int most, int value)
    {
        int seen;
        while (value > (seen = Volatile.Read(ref most)))
        {
            _ = Interlocked.CompareExchange(ref most, value, seen);
        }
    }
}
