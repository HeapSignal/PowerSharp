// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>
/// The whole percentages of charts are read as an integer and as a percent string in a file of either class. A Strict file is written with integers: its schema has only the percent string, but
/// PowerPoint offers to repair a file that has it (docs/testing/manual/strict-output.md).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-032")]
[Requirement("FR-PPTX-186")]
public sealed class ChartPercentageFormTests
{
    private const string S = ChartDeck.Series;
    private const string Ids = ChartDeck.AxisIds;
    private const string Axes = ChartDeck.Axes;
    private const string PlotArea = "<c:plotArea><c:layout/>";

    // Every element of the table, with a value that is not its default.
    private static readonly (string Element, int Value, string Chart, Func<Chart, int?> Read)[] s_values =
    [
        ("gapWidth", 70, PlotArea + "<c:barChart>" + S + "<c:gapWidth val=\"70\"/>" + Ids + "</c:barChart>" + Axes, static chart => ((BarChartGroup)chart.PlotArea.Groups[0]).GapWidth),
        ("overlap", -20, PlotArea + "<c:barChart>" + S + "<c:overlap val=\"-20\"/>" + Ids + "</c:barChart>" + Axes, static chart => ((BarChartGroup)chart.PlotArea.Groups[0]).Overlap),
        ("lblOffset", 50, PlotArea + "<c:barChart>" + S + Ids + "</c:barChart>" + Axes.Replace("</c:catAx>", "<c:lblOffset val=\"50\"/></c:catAx>", StringComparison.Ordinal), static chart => chart.PlotArea.Axes[0].LabelOffset),
        ("gapDepth", 30, PlotArea + "<c:bar3DChart>" + S + "<c:gapDepth val=\"30\"/>" + Ids + "<c:axId val=\"0\"/></c:bar3DChart>" + Axes, static chart => ((BarChartGroup)chart.PlotArea.Groups[0]).GapDepth),
        ("holeSize", 60, PlotArea + "<c:doughnutChart>" + S + "<c:holeSize val=\"60\"/></c:doughnutChart>", static chart => ((DoughnutChartGroup)chart.PlotArea.Groups[0]).HoleSize),
        ("secondPieSize", 40, PlotArea + "<c:ofPieChart><c:ofPieType val=\"pie\"/>" + S + "<c:secondPieSize val=\"40\"/></c:ofPieChart>", static chart => ((OfPieChartGroup)chart.PlotArea.Groups[0]).SecondPieSize),
        ("bubbleScale", 80, PlotArea + "<c:bubbleChart>" + S + "<c:bubbleScale val=\"80\"/>" + Ids + "</c:bubbleChart>" + Axes, static chart => ((BubbleChartGroup)chart.PlotArea.Groups[0]).BubbleScale),
        ("hPercent", 60, "<c:view3D><c:hPercent val=\"60\"/></c:view3D>" + PlotArea + "<c:barChart>" + S + Ids + "</c:barChart>" + Axes, static chart => chart.View3D.HeightPercent),
        ("depthPercent", 110, "<c:view3D><c:depthPercent val=\"110\"/></c:view3D>" + PlotArea + "<c:barChart>" + S + Ids + "</c:barChart>" + Axes, static chart => chart.View3D.DepthPercent),
        ("thickness", 5, "<c:floor><c:thickness val=\"5\"/></c:floor>" + PlotArea + "<c:barChart>" + S + Ids + "</c:barChart>" + Axes, static chart => chart.Floor.Thickness),
    ];

    [TestMethod]
    public void TheTable_HasEveryPercentageOfTheSchema()
    {
        CollectionAssert.AreEquivalent(StrictChartPercentages.Elements.ToArray(), s_values.Select(static value => value.Element).ToArray());
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional, false)]
    [DataRow(OoxmlConformance.Transitional, true)]
    [DataRow(OoxmlConformance.Strict, false)]
    [DataRow(OoxmlConformance.Strict, true)]
    public void EitherForm_InAFileOfEitherClass_IsRead_AndKeepsItsValue(OoxmlConformance conformance, bool isPercentString)
    {
        foreach ((string element, int value, string content, Func<Chart, int?> read) in s_values)
        {
            string context = $"{conformance} {element} {(isPercentString ? "percent string" : "integer")}";
            Presentation source = new ChartDeck { Space = "<c:chart>" + content + "</c:plotArea></c:chart>" }.Load();
            byte[] file = SetForm(Save(source, conformance), element, value, isPercentString);

            Presentation loaded = PageRoundTrip.Load(file);
            Assert.AreEqual(conformance, loaded.SourceConformance, context);
            Assert.AreEqual(value, read(ChartDeck.FrameOf(loaded).Chart), context);

            // A chart that nobody changed keeps the form it has; written from the model, it has the integer in both classes.
            byte[] kept = Save(loaded, conformance, rewrite: false);
            Assert.AreEqual(value, read(ChartDeck.FrameOf(PageRoundTrip.Load(kept)).Chart), context);
            Assert.Contains("<c:" + element + " val=\"" + value + (isPercentString ? "%" : string.Empty) + "\"", ChartDeck.Text(kept, "ppt/charts/chart1.xml"), context);

            byte[] written = Save(loaded, conformance);
            Assert.AreEqual(value, read(ChartDeck.FrameOf(PageRoundTrip.Load(written)).Chart), context);
            Assert.Contains("<c:" + element + " val=\"" + value + "\"", ChartDeck.Text(written, "ppt/charts/chart1.xml"), context);
            Assert.IsEmpty(StrictChartPercentages.FindRefused(written), context);
        }
    }

    // Rewriting writes the charts from the model, which gives every percentage as an integer (FR-PPTX-067).
    private static byte[] Save(Presentation presentation, OoxmlConformance conformance, bool rewrite = true)
    {
        return ChartDeck.Save(presentation, new SaveOptions { Pptx = new PptxSaveOptions { Conformance = conformance, ForceRewrite = rewrite } });
    }

    // Changes the text of the part, so that the file is what another program could have written.
    private static byte[] SetForm(byte[] file, string element, int value, bool isPercentString)
    {
        string xml = ChartDeck.Text(file, "ppt/charts/chart1.xml");
        string integer = "<c:" + element + " val=\"" + value + "\"";
        Assert.Contains(integer, xml);
        if (!isPercentString)
        {
            return file;
        }

        using var stream = new MemoryStream();
        stream.Write(file);
        using (var package = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            using Stream part = package.GetEntry("ppt/charts/chart1.xml")!.Open();
            part.SetLength(0);
            part.Write(Encoding.UTF8.GetBytes(xml.Replace(integer, "<c:" + element + " val=\"" + value + "%\"", StringComparison.Ordinal)));
        }

        return stream.ToArray();
    }
}
