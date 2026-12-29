// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Ppt;

/// <summary>
/// The mapping tables of spec 22 against PowerPoint (T22.26.06, TR-PPT-006): a deck that PowerPoint saved as PPT, read and saved as PPTX here, against the PPTX that PowerPoint made of it.
/// </summary>
/// <remarks>
/// Each test compares one property for each shape or slide, and each value counts. PowerPoint stores every transition that is newer than the format as a fade, so the pair of the transitions has the
/// ones that the format knows; which of them a newer one becomes here is a choice of the writer (spec 22 section 5.7).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPT-006")]
public sealed partial class MappingPairTests
{
    private static readonly XNamespace s_drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_presentation = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    public void GradientAngles_AreThoseOfPowerPoint()
    {
        Compare("ppt-shape-formats", 85, static page => OfShapes(page, static shape =>
            string.Join(' ', Properties(shape).Elements(s_drawing + "gradFill").Elements(s_drawing + "lin").Select(static line => $"{(string?)line.Attribute("ang")}/{(string?)line.Attribute("scaled")}"))));
    }

    [TestMethod]
    public void PatternMasks_AreThoseOfPowerPoint()
    {
        Compare("ppt-shape-formats", 54, static page => OfShapes(page, static shape =>
            string.Join(' ', Properties(shape).Descendants(s_drawing + "pattFill").Select(static fill => (string?)fill.Attribute("prst")))));
    }

    [TestMethod]
    public void AdjustValues_AreThoseOfPowerPoint()
    {
        Compare("ppt-shape-types", 592, static page => OfShapes(page, static shape =>
            string.Join(' ', Properties(shape).Elements(s_drawing + "prstGeom").Select(static geometry =>
                (string?)geometry.Attribute("prst") + string.Concat(geometry.Descendants(s_drawing + "gd").Select(static guide => $" {(string?)guide.Attribute("name")}={(string?)guide.Attribute("fmla")}"))))));
    }

    [TestMethod]
    [Requirement("FR-PPT-178")]
    public void ContrastPoints_AreThoseOfPowerPoint()
    {
        Compare("ppt-shape-formats", 21, static page => OfShapes(page, static shape =>
            string.Join(' ', shape.Descendants(s_drawing + "lum").Select(static effect => $"{(string?)effect.Attribute("bright")}/{(string?)effect.Attribute("contrast")}"))));
    }

    [TestMethod]
    public void Transitions_AreThoseOfPowerPoint()
    {
        Compare("ppt-transitions", 157, static page => page.Descendants(s_presentation + "transition").Take(1)
            .Select(static transition => (string.Empty, string.Join(' ', transition.DescendantsAndSelf().Select(static element => element.Name.LocalName + string.Concat(element.Attributes()
                .Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name.NamespaceName.Length == 0)
                .OrderBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
                .Select(static attribute => $" {attribute.Name.LocalName}={attribute.Value}")))))));
    }

    private static void Compare(string name, int values, Func<XElement, IEnumerable<(string Name, string Value)>> read)
    {
        string id = "team-authored/" + name;
        byte[] expected = Read(id + "-converted");
        using var presentation = Presentation.Load(Read(id), new LoadOptions { Format = DocumentFormat.Ppt });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        string[] ofPowerPoint = ReadPages(expected, read);
        string[] here = ReadPages(output.ToArray(), read);

        Assert.HasCount(values, ofPowerPoint);
        string[] differences = [.. ofPowerPoint.Except(here).Select(static line => "PowerPoint: " + line), .. here.Except(ofPowerPoint).Select(static line => "here: " + line)];
        Assert.IsEmpty(differences, string.Join('\n', differences.Take(40)));
        Assert.HasCount(values, here);
    }

    private static string[] ReadPages(byte[] package, Func<XElement, IEnumerable<(string Name, string Value)>> read)
    {
        using var archive = new ZipArchive(new MemoryStream(package, false));
        var lines = new List<string>();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (PagePart().Match(entry.FullName) is not { Success: true } match)
            {
                continue;
            }

            using Stream content = entry.Open();
            foreach ((string name, string value) in read(XElement.Load(content)))
            {
                if (value.Length > 0)
                {
                    lines.Add(string.Create(CultureInfo.InvariantCulture, $"slide {match.Groups[1].Value} '{name}': {value}"));
                }
            }
        }

        return [.. lines.Order(StringComparer.Ordinal)];
    }

    private static IEnumerable<(string Name, string Value)> OfShapes(XElement page, Func<XElement, string> read)
    {
        return page.Descendants()
            .Where(static element => element.Name == s_presentation + "sp" || element.Name == s_presentation + "pic" || element.Name == s_presentation + "cxnSp")
            .Select(shape => ((string?)shape.Descendants(s_presentation + "cNvPr").First().Attribute("name") ?? string.Empty, read(shape)));
    }

    private static IEnumerable<XElement> Properties(XElement shape)
    {
        return shape.Elements(s_presentation + "spPr");
    }

    private static byte[] Read(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    [GeneratedRegex(@"^ppt/slides/slide(\d+)\.xml$", RegexOptions.CultureInvariant)]
    private static partial Regex PagePart();
}
