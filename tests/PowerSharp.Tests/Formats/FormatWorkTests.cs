// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats;

namespace PowerSharp.Tests.Formats;

/// <summary>The work of a load or a save where there is only one thread. The browser itself is tested by the playground of the documentation site, which binds a template.</summary>
[TestClass]
[TestCategory("FR-PLT-012")]
public sealed class FormatWorkTests
{
    [TestMethod]
    public void Now_RunsTheWorkOnThisThread_AndIsCompleteAfterwards()
    {
        int thread = 0;
        Task<int> task = FormatWork.Now(() => { thread = Environment.CurrentManagedThreadId; return 7; }, CancellationToken.None);

        Assert.IsTrue(task.IsCompletedSuccessfully);
        Assert.AreEqual(7, task.Result);
        Assert.AreEqual(Environment.CurrentManagedThreadId, thread);
    }

    [TestMethod]
    public void Now_WorkThatFails_FailsTheTask_AndThrowsNothing()
    {
        Task<int> task = FormatWork.Now<int>(static () => throw new InvalidOperationException("no"), CancellationToken.None);

        Assert.IsTrue(task.IsFaulted);
        Assert.AreEqual("no", Assert.ThrowsExactly<InvalidOperationException>(() => task.GetAwaiter().GetResult()).Message);
    }

    [TestMethod]
    public void Now_WithACanceledToken_DoesNotStart()
    {
        bool isStarted = false;
        Task<bool> task = FormatWork.Now(() => isStarted = true, new CancellationToken(canceled: true));

        Assert.IsTrue(task.IsCanceled);
        Assert.IsFalse(isStarted);
    }

    [TestMethod]
    public void Now_WorkThatIsCanceled_CancelsTheTask()
    {
        using var source = new CancellationTokenSource();
        Task<int> task = FormatWork.Now<int>(() => { source.Cancel(); source.Token.ThrowIfCancellationRequested(); return 0; }, source.Token);

        Assert.IsTrue(task.IsCanceled);
    }
}
