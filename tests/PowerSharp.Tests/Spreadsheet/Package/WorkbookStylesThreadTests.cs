// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Package;

/// <summary>Several threads may read one presentation, and with it the cells of one workbook (NFR-NFR-155). The nightly run of ConcurrentReadStressTests found that the formats were kept without care for that.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-155")]
public sealed class WorkbookStylesThreadTests
{
    [TestMethod]
    public void Resolve_FromEightThreadsAtOnce_GivesEachItsFormat()
    {
        const int Formats = 400;
        for (int round = 0; round < 20; round++)
        {
            var styles = new WorkbookStyles(
                [.. Enumerable.Range(0, Formats).Select(static index => 200 + index)],
                Enumerable.Range(0, Formats).ToDictionary(static index => 200 + index, static index => "0.0\"" + index + "\""),
                null,
                NumberFormatCulture.Invariant,
                new DiagnosticsReporter(new CollectingDiagnosticsSink()),
                "/xl/styles.xml");
            using var start = new Barrier(8);
            string?[][] codes = new string?[8][];
            Thread[] threads = [.. Enumerable.Range(0, 8).Select(thread => new Thread(() =>
            {
                start.SignalAndWait();
                codes[thread] = [.. Enumerable.Range(0, Formats).Select(index => styles.Resolve(index).Code)];
            }))];
            foreach (Thread thread in threads)
            {
                thread.Start();
            }

            foreach (Thread thread in threads)
            {
                thread.Join();
            }

            string?[] expected = [.. Enumerable.Range(0, Formats).Select(static index => "0.0\"" + index + "\"")];
            foreach (string?[] actual in codes)
            {
                CollectionAssert.AreEqual(expected, actual);
            }
        }
    }
}
