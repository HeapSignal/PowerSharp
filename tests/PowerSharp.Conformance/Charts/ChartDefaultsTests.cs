// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// Table 5.14.1 of spec 16 (SR-CHM-130, SR-CHM-131): each element of the table is taken out of a chart. A chart written from the model has it again with the value of the table where the writer always writes it, and
/// does not have it where only a declared one is written.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class ChartDefaultsTests
{
    private static readonly XNamespace s_c = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    // Rows whose writer column names a rule of its own, which has its own tests, and the elements that a chart cannot be without. No hole has no valid c:holeSize, so the element is left out then.
    private static readonly string[] s_ruled = ["c:style", "c:order", "c:period", "c:errDir", "c:barDir", "c:ofPieType", "c:radarStyle", "c:scatterStyle", "c:crossesAt", "c:holeSize", "c:errBarType", "c:errValType", "c:numFmt"];

    // What a row says in parentheses about the place of its element.
    private static readonly Dictionary<string, string> s_places = new(StringComparer.Ordinal)
    {
        ["2D line group"] = "^lineChart$",
        ["line and scatter series"] = "^ser$",
        ["bar and bubble series"] = "^ser$",
        ["bubble series"] = "^ser$",
        ["bubble group"] = "^bubbleChart$",
        ["axis"] = "Ax$",
        ["category and date axes"] = "^(cat|date)Ax$",
        ["title, legend"] = "^(title|legend)$",
        ["pie family"] = "^dLbls$",
        ["bar groups"] = "^bar(3D)?Chart$",
        ["line and area groups"] = "^(line|area)(3D)?Chart$",
        ["3D bar group"] = "^bar3DChart$",
        ["marker"] = "^marker$",
    };

    public static IEnumerable<object[]> Elements => ChartMappingTable.Read(CorpusApi.Default.RepositoryRoot).Where(static row => row.Table == "5.14.1")
        .SelectMany(static row => ChartEqualForms.NamesOf(row).Except(s_ruled).Select(name => new object[] { row.Cells[0], name, row.Cells[4].StartsWith("Always", StringComparison.Ordinal), ChartEqualForms.DefaultOf(row)! }));

    [TestMethod]
    [DynamicData(nameof(Elements))]
    public void AnAbsentElement_IsWrittenAsTheTableSays(string row, string name, bool isAlways, string? value)
    {
        XName element = s_c + name[2..];
        string? place = Regex.Match(row, "`" + name + "`[^`(]*\\(([^)]*)\\)", RegexOptions.CultureInvariant) is { Success: true } said ? s_places.GetValueOrDefault(said.Groups[1].Value) : null;
        int tried = 0;
        foreach (ChartPackage package in Donors())
        {
            foreach (string part in package.ChartFamily.Where(ChartCorpus.IsChart).ToArray())
            {
                XElement root = package.Xml(part);
                XElement? found = root.Descendants(element).FirstOrDefault(found => found.Attribute("val") is not null && (place is null || Regex.IsMatch(found.Parent!.Name.LocalName, place, RegexOptions.CultureInvariant)));
                if (found is null)
                {
                    continue;
                }

                string path = PathOf(found.Parent!);
                found.Remove();
                byte[] old = package[part];
                package.SetXml(part, root);
                byte[] written = FeatureCorpus.Rewrite(package.ToArray());
                package[part] = old;

                XElement parent = ChartPackage.Read(written).Xml(part).DescendantsAndSelf().Single(other => PathOf(other) == path);
                string? actual = parent.Element(element)?.Attribute("val")!.Value;
                Assert.AreEqual(isAlways ? value : null, actual is "true" ? "1" : actual is "false" ? "0" : actual, $"{part}{path}/{name}");
                if (++tried == 3)
                {
                    return;
                }
            }
        }

        Assert.IsGreaterThan(0, tried, "No chart has " + name);
    }

    private static IEnumerable<ChartPackage> Donors()
    {
        return new[] { ChartPackage.Read(ChartDecks.Declared()) }.Concat(ChartDecks.All.Concat(ChartEdits.All.Where(static edit => edit.Key != "presets")).Select(static deck => deck.Value).Select(static make => ChartPackage.Read(make())))
            .Concat(ChartTypes.All.Where(static type => type is not (ChartVariant.Combination or ChartVariant.Unknown)).Select(static type => ChartPackage.Read(ChartEdits.Create(type))));
    }

    private static string PathOf(XElement element)
    {
        return element.Parent is { } parent ? $"{PathOf(parent)}/{element.Name.LocalName}[{element.ElementsBeforeSelf(element.Name).Count()}]" : "/" + element.Name.LocalName;
    }
}
