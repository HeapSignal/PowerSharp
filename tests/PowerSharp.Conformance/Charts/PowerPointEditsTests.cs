// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Testing;
using static PowerSharp.Conformance.Charts.ChartScenarios;

namespace PowerSharp.Conformance.Charts;

/// <summary>The comparison with PowerPoint's files, with decks made here in their place.</summary>
[TestClass]
[Requirement("TR-CHM-015")]
[Requirement("TR-CHM-016")]
public sealed class PowerPointEditsTests
{
    private const string Reference = """{"corpus": "x", "before": "before.pptx", "after": "after.pptx"}""";

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheSameEdit_HasNoDifference(bool isWholeChart)
    {
        Assert.IsEmpty(Compare(isWholeChart, "[]", static after => after));
    }

    [TestMethod]
    [DataRow(false, "edit: caches/8: expected val Sheet1!$C$2:$C$3 2 General: 0=5 1=99, actual val Sheet1!$C$2:$C$3 2 General: 0=5 1=6")]
    [DataRow(true, "edit: /c:chartSpace/c:chart/c:plotArea/c:barChart/c:ser[2]/c:val/c:numRef/c:numCache/c:pt[2]/c:v/text(): Text, expected \"99\", actual \"6\"")]
    public void AnotherCache_IsADifference(bool isWholeChart, string expected)
    {
        string fault = Compare(isWholeChart, "[]", static after => EditChart(after, static chart => chart.Descendants(chart.Name.Namespace + "v").Last(static value => value.Value == "6").Value = "99")).Single();

        Assert.AreEqual(expected, fault);
    }

    [TestMethod]
    public void AnotherCell_IsADifference()
    {
        string fault = Compare(true, "[]", static after => EditSheet(after, static sheet => Row(sheet, 3).Elements().Last().Element(sheet.Name.Namespace + "v")!.Value = "98")).Single();

        Assert.AreEqual("edit: cells/3: expected b | 2 | 98, actual b | 2 | 6", fault);
    }

    [TestMethod]
    [DataRow("""[{"path": "/c:chartSpace/c:lang*", "reason": "PowerPoint writes the language of its user"}]""", 0)]
    [DataRow("""[{"scenario": "edit", "path": "/c:chartSpace/c:lang*", "reason": "PowerPoint writes the language of its user"}]""", 0)]
    [DataRow("""[{"scenario": "other", "path": "/c:chartSpace/c:lang*", "reason": "PowerPoint writes the language of its user"}]""", 1)]
    [DataRow("""[{"path": "/c:chartSpace/c:lang*", "reason": "a"}, {"path": "/c:chartSpace/c:style*", "reason": "It is not needed"}]""", 1)]
    [DataRow("""[{"path": "/c:chartSpace/c:lang*", "difference": "MissingElement, expected \"<c:lang val=\"nb-NO\"/>\", actual nothing", "reason": "PowerPoint writes the language of its user"}]""", 0)]
    [DataRow("""[{"path": "/c:chartSpace/c:lang*", "difference": "MissingElement, expected \"<c:lang val=\"en-US\"/>\", actual nothing", "reason": "Another language"}]""", 2)]
    [DataRow("[]", 1)]
    public void OnlyWhatTheManifestAccepts_IsIgnored(string accepted, int count)
    {
        IReadOnlyList<string> faults = Compare(true, accepted, static after => EditChart(after, static chart =>
        {
            chart.Elements(chart.Name.Namespace + "lang").Remove();
            chart.Element(chart.Name.Namespace + "roundedCorners")!.AddBeforeSelf(new XElement(chart.Name.Namespace + "lang", new XAttribute("val", "nb-NO")));
        }));

        Assert.HasCount(count, faults, string.Join('\n', faults));
    }

    private static IReadOnlyList<string> Compare(bool isWholeChart, string accepted, Func<byte[], byte[]> change)
    {
        using Presentation original = New(ChartVariant.ClusteredColumn, new NewChartData(["a", "b"], [new("North", [1, 2])]));
        byte[] before = Save(original);
        byte[] after = change(Edit("edit", before));
        var manifest = JsonElement.Parse($$"""{"acceptedDifferences": {{accepted}}, "scenarios": [{"name": "edit", "reference": {{Reference}}}, {"name": "open", "reference": null}]}""");
        return PowerPointEdits.Compare(manifest, isWholeChart, Edit, (corpus, name) => corpus != "x" ? throw new ArgumentException(corpus, nameof(corpus)) : name == "before.pptx" ? before : after);
    }

    private static byte[] Edit(string scenario, byte[] deck)
    {
        Assert.AreEqual("edit", scenario);
        using var presentation = Presentation.Load(new MemoryStream(deck));
        _ = ChartOf(presentation).Data.AddSeries("East", [5, 6]);
        return Save(presentation);
    }

    private static byte[] EditChart(byte[] deck, Action<XElement> edit)
    {
        using var stream = new MemoryStream();
        stream.Write(deck);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        using (Stream part = package.Entries.Single(static entry => entry.FullName.StartsWith("ppt/charts/chart", StringComparison.Ordinal)).Open())
        {
            var root = XElement.Load(part);
            edit(root);
            part.SetLength(0);
            root.Save(part);
        }

        return stream.ToArray();
    }
}
