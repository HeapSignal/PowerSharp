// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Tests.Formats;

/// <summary>The switches that leave a format out of a program (T35.08.05, NFR-NFR-141). They hold for the whole process, so no other test runs beside these.</summary>
[TestClass]
[DoNotParallelize]
public sealed class FormatFeaturesTests
{
    [TestMethod]
    [TestCategory("T35.08.05")]
    public void WithoutASwitchEveryFormatIsThere()
    {
        var table = FormatTable.CreateBuiltIn();
        foreach (DocumentFormat format in new[] { DocumentFormat.Pptx, DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot, DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp })
        {
            Assert.IsNotNull(table.GetReader(format));
            Assert.IsNotNull(table.GetWriter(format));
            Assert.IsNull(FormatFeatures.SwitchThatLeavesOut(format));
        }
    }

    [TestMethod]
    [TestCategory("T35.08.05")]
    [DataRow(FormatFeatures.PptSwitchName, new[] { DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot }, DocumentFormat.Odp)]
    [DataRow(FormatFeatures.OdfSwitchName, new[] { DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp }, DocumentFormat.Ppt)]
    public void ASwitchLeavesItsFormatsOutAndTheErrorNamesIt(string name, DocumentFormat[] left, DocumentFormat other)
    {
        AppContext.SetSwitch(name, false);
        try
        {
            var table = FormatTable.CreateBuiltIn();
            foreach (DocumentFormat format in left)
            {
                StringAssert.Contains(Assert.ThrowsExactly<UnsupportedFormatException>(() => table.GetReader(format)).Message, name, StringComparison.Ordinal);
                StringAssert.Contains(Assert.ThrowsExactly<UnsupportedFormatException>(() => table.GetWriter(format)).Message, name, StringComparison.Ordinal);
            }

            Assert.IsNotNull(table.GetReader(DocumentFormat.Pptx));
            Assert.IsNotNull(table.GetReader(other));
            Assert.AreEqual(2, table.Readers.Count);
        }
        finally
        {
            AppContext.SetSwitch(name, true);
        }
    }
}
