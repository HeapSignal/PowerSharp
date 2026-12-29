// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Conformance.Corpora;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Charts;

/// <summary>
/// Every part of a chart that is written is valid against the schemas of ECMA-376 part 1 and those of [MS-ODRAWXML] (T16.02.02): the whole corpus written from the model, and new and edited charts. The revision of the
/// extension schemas is in <c>tests/PowerSharp.Conformance/Schemas/chart-extensions/README.md</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Schema)]
[Requirement("TR-CHM-002")]
[Requirement("SR-CHM-131")]
[Requirement("SR-CHM-132")]
public sealed class ChartSchemaTests
{
    private static readonly HashSet<string> s_extensionRoots = new(StringComparer.Ordinal) { "http://schemas.microsoft.com/office/drawing/2014/chartex", "http://schemas.microsoft.com/office/drawing/2012/chartStyle" };

    public TestContext TestContext { get; set; } = null!;

    public static IEnumerable<string> Files()
    {
        return ChartCorpus.Ids();
    }

    public static IEnumerable<string> Scenarios()
    {
        return ChartEdits.All.Keys;
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void ChartsWrittenFromTheModel_AreValid(string id)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] input = ChartCorpus.ReadAllBytes(id);

        // What is wrong in the input stays wrong: PowerSharp keeps what it does not change (FR-TST-194).
        HashSet<SchemaFindingKey> known = [.. Validate(sets, input).Findings.Select(SchemaFindingKey.Of)];
        byte[] written = FeatureCorpus.Rewrite(input);
        SchemaValidationResult result = Validate(sets, written);

        AssertCovered(written, result, id);
        Assert.IsEmpty(StrictChartPercentages.FindRefused(written), id);
        string[] errors = [.. result.Findings.Where(finding => !known.Contains(SchemaFindingKey.Of(finding))).Select(static finding => finding.ToString())];
        TestContext.WriteLine($"{id}: {known.Count} errors of the input.");
        Assert.IsEmpty(errors, $"{id}: {errors.Length} schema errors that the input does not have:\n{string.Join('\n', errors.Take(15))}");
    }

    [TestMethod]
    [DynamicData(nameof(Scenarios))]
    public void EditedCharts_AreValid(string scenario)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        byte[] written = ChartEdits.All[scenario]();
        SchemaValidationResult result = Validate(sets, written);

        AssertCovered(written, result, scenario);
        Assert.IsEmpty(result.Findings, $"{scenario}:\n{string.Join('\n', result.Findings.Take(15))}");
    }

    // The schema has no c:overlap in a 3D bar chart.
    [TestMethod]
    public void AnInvalidPart_IsFound()
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        using Presentation presentation = ChartScenarios.New(ChartVariant.ClusteredColumn3D, new NewChartData(["a", "b"], [new("North", [1, 2])]));
        var package = ChartPackage.Read(ChartScenarios.Save(presentation));
        string part = package.ChartFamily.Single(static name => ChartCorpus.IsChart(name));
        XElement root = package.Xml(part);
        XNamespace c = root.Name.Namespace;
        root.Descendants(c + "bar3DChart").Single().Elements(c + "ser").Last().AddAfterSelf(new XElement(c + "overlap", new XAttribute("val", 0)));
        package.SetXml(part, root);

        SchemaFinding[] findings = [.. Validate(sets, package.ToArray()).Findings];

        Assert.IsNotEmpty(findings);
        StringAssert.Contains(findings[0].ToString(), "/" + part);
        StringAssert.Contains(findings[0].ToString(), "bar3DChart");
        StringAssert.Contains(findings[0].ToString(), "overlap");
    }

    // AssertCovered relies on this for the parts without a root in the base schemas.
    [TestMethod]
    [DataRow("ppt/charts/chartEx")]
    [DataRow("ppt/charts/style")]
    [DataRow("ppt/charts/colors")]
    public void AnInvalidPartOfAnExtension_IsFound(string start)
    {
        SchemaSets sets = PackageSchemaTests.RequireAllSchemas();
        var package = ChartPackage.Read(ChartEdits.All["extended-map"]());
        string part = package.ChartFamily.First(name => name.StartsWith(start, StringComparison.Ordinal));
        XElement root = package.Xml(part);
        root.AddFirst(new XElement(root.Name.Namespace + "unknown"));
        package.SetXml(part, root);

        SchemaFinding[] findings = [.. Validate(sets, package.ToArray()).Findings];

        Assert.IsTrue(findings.Any(finding => finding.ToString().Contains("/" + part, StringComparison.Ordinal)), string.Join('\n', findings.Take(5)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    public void TheRevisionOfTheExtensionSchemas_IsRecorded()
    {
        string folder = Path.Combine(PowerSharp.Testing.Corpus.Corpus.Default.RepositoryRoot, "tests", "PowerSharp.Conformance", "Schemas", "chart-extensions");
        string readme = File.ReadAllText(Path.Combine(folder, "README.md"), Encoding.UTF8);
        string manifest = File.ReadAllText(Path.Combine(PowerSharp.Testing.Corpus.Corpus.Default.RepositoryRoot, "tests", "external-suites.json"), Encoding.UTF8);
        foreach (string value in readme.Split('\n').Where(static line => line.StartsWith("| Revision", StringComparison.Ordinal) || line.StartsWith("| SHA-256", StringComparison.Ordinal)).Select(static line => line.Split('|')[2].Trim(' ', '`')))
        {
            StringAssert.Contains(manifest, value, "tests/external-suites.json has another revision than " + folder + "/README.md.");
        }
    }

    // Four forms of PowerPoint differ from the listings.
    // The percentages of charts are integers in Strict files, too, on purpose (SR-CHM-032).
    private static SchemaValidationResult Validate(SchemaSets sets, byte[] package)
    {
        return new SchemaValidator(sets).Validate(new MemoryStream(PrintedChartSchema.Convert(StrictChartPercentages.ToSchemaForm(package))));
    }

    // A part that the validator does not know would be no finding. Extended charts, styles and colors have no root in the base schemas: the second pass validates them whole, by their namespace.
    private static void AssertCovered(byte[] written, SchemaValidationResult result, string message)
    {
        var validated = result.ValidatedParts.Select(static part => part.TrimStart('/')).ToHashSet(StringComparer.Ordinal);
        var package = ChartPackage.Read(written);
        string[] missing = [.. package.ChartFamily.Where(part => !validated.Contains(part) && !s_extensionRoots.Contains(package.Xml(part).Name.NamespaceName))];
        Assert.IsEmpty(missing, message + ": parts that nothing validated: " + string.Join(' ', missing));
    }
}
