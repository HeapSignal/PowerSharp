// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>
/// The structure tree of a file with a SmartArt diagram tagged as lists (T18.32.03, FR-SMA-272), against the rules of ISO 32000-1 table 336 that a validator checks too: a list has one caption, first,
/// and items; an item has a body; a list below another stands in the body of its item.
/// </summary>
[TestClass]
[Requirement("FR-SMA-272")]
[Requirement("TR-SMA-022")]
public sealed class SmartArtListTests
{
    [TestMethod]
    public void NodesAreNestedLists_WithTheDescriptionAsCaption()
    {
        byte[] file = Export(SmartArtTagging.StructuredList);

        string tree = TaggedPdf.Tree(file);
        Assert.DoesNotContain("Figure", tree);
        Assert.HasCount(3, TaggedPdf.Elements(file, "L"));
        Assert.HasCount(6, TaggedPdf.Elements(file, "LI"));
        Assert.HasCount(6, TaggedPdf.Elements(file, "LBody"));
        string caption = TaggedPdf.Elements(file, "Caption").Single();
        Assert.Contains("(The steps of the project)", caption);

        foreach ((string Type, List<string> Kids) element in Read(tree))
        {
            switch (element.Type)
            {
                case "L":
                    Assert.IsTrue(element.Kids.Skip(element.Kids[0] == "Caption" ? 1 : 0).All(static kid => kid == "LI"), string.Join(' ', element.Kids));
                    break;
                case "LI":
                    Assert.AreEqual("LBody", string.Join(' ', element.Kids));
                    break;
                default:
                    Assert.DoesNotContain("LI", element.Kids, element.Type);
                    Assert.DoesNotContain("LBody", element.Kids, element.Type);
                    Assert.IsTrue(!element.Kids.Contains("L") || element.Type is "LBody" or "Sect" or "Document", element.Type);
                    break;
            }
        }
    }

    [TestMethod]
    public void TheDefault_IsOneFigureWithTheDescription()
    {
        byte[] file = Export(SmartArtTagging.Figure);

        Assert.Contains("/Alt(The steps of the project)", TaggedPdf.Elements(file, "Figure").Single());
        Assert.IsEmpty(TaggedPdf.Elements(file, "L"));
    }

    private static byte[] Export(SmartArtTagging tagging)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        var bounds = new Rect2D(Length.FromPoints(20), Length.FromPoints(20), Length.FromPoints(600), Length.FromPoints(400));
        slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicBlockList, new SmartArtCreateOptions
        {
            Nodes = [new("Plan", [new("Ask the people", [new("All of them")]), new("Write it down")]), new("Build"), new("Ship")],
        }).AltText = "The steps of the project";
        DisplayList page = slide.BuildDisplayList(new RenderOptions { Structure = StructureMode.Tagged, SmartArtTagging = tagging });
        byte[] file = ExportedPdf.Export([page], TaggedPdf.Settings);
        ReachabilityCheck.AssertAllReachable(file);
        return file;
    }

    // The elements of TaggedPdf.Tree with the types of their kids.
    private static List<(string Type, List<string> Kids)> Read(string tree)
    {
        var all = new List<(string Type, List<string> Kids)>();
        var open = new Stack<List<string>>();
        open.Push([]);
        List<string> last = [];
        foreach (Match token in Regex.Matches(Regex.Replace(tree, @"\[[^\]]*\]", string.Empty), @"\w+|[()]"))
        {
            switch (token.Value)
            {
                case "(":
                    open.Push(last);
                    break;
                case ")":
                    _ = open.Pop();
                    break;
                default:
                    open.Peek().Add(token.Value);
                    last = [];
                    all.Add((token.Value, last));
                    break;
            }
        }

        return all;
    }
}
