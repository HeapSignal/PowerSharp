// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.AgentInterface.History;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// The customer data of a shape (<c>p:nvPr/p:custDataLst</c>): <see cref="Shape.AppData"/> through a load, edits, a clone, a removal and a save (T09.29.01).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-203")]
[Requirement("SR-DOM-010")]
[Requirement("SR-DOM-072")]
public sealed class ShapeCustomDataTests
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    [TestMethod]
    public void Load_ShapeWithTagsAndAnItem_HasBoth()
    {
        using Presentation presentation = Load(Build());
        PowerSharp.AppData data = Find(presentation, "Tagged").AppData;

        Assert.AreEqual("1", data.Tags["KEY"]);
        Assert.HasCount(1, data.Tags);
        Assert.AreSame(presentation.CustomXmlParts[0], data.Parts.Single());
        Assert.AreEqual(1, presentation.CustomXmlParts[0].ReferenceCount);
    }

    [TestMethod]
    public void Save_EditedTags_WritesTheTagsPartOnly()
    {
        byte[] source = Build();
        using Presentation presentation = Load(source);
        Find(presentation, "Tagged").AppData.Tags["KEY"] = "2";

        byte[] saved = Save(presentation);

        using Presentation again = Load(saved);
        PowerSharp.AppData data = Find(again, "Tagged").AppData;
        Assert.AreEqual("2", data.Tags["KEY"]);
        Assert.HasCount(1, data.Parts);
        CollectionAssert.AreEqual(Names(source), Names(saved));
    }

    [TestMethod]
    public void Save_EmptiedCustomData_WritesNoListAndNoTagsPart()
    {
        using Presentation presentation = Load(Build());
        PowerSharp.AppData data = Find(presentation, "Tagged").AppData;
        data.Tags.Clear();
        Assert.IsTrue(data.RemovePart(presentation.CustomXmlParts[0]));

        byte[] saved = Save(presentation);

        using var zip = new ZipArchive(new MemoryStream(saved), ZipArchiveMode.Read);
        Assert.IsEmpty(Read(zip, MinimalPptx.SlidePartName.TrimStart('/')).Descendants(XName.Get("custDataLst", P)));
        CollectionAssert.DoesNotContain(Names(saved), "ppt/tags/tag1.xml");
        CollectionAssert.Contains(Names(saved), "customXml/item1.xml");
    }

    [TestMethod]
    public void Save_CustomDataThatWereOnlyLookedAt_LeavesAPageWithoutTagsUnchanged()
    {
        byte[] source = MinimalPptx.Transitional();
        using Presentation presentation = Load(source);
        foreach (Shape shape in presentation.Slides[0].Shapes.Descendants())
        {
            Assert.IsEmpty(shape.AppData.Tags);
        }

        byte[] saved = Save(presentation);
        using var before = new ZipArchive(new MemoryStream(source), ZipArchiveMode.Read);
        using var after = new ZipArchive(new MemoryStream(saved), ZipArchiveMode.Read);
        Assert.IsTrue(XNode.DeepEquals(Read(before, MinimalPptx.SlidePartName.TrimStart('/')), Read(after, MinimalPptx.SlidePartName.TrimStart('/'))));
        CollectionAssert.AreEqual(Names(source), Names(saved));
    }

    [TestMethod]
    public void Save_NewShapes_EachHaveTheirOwnTagsPart()
    {
        using Presentation presentation = Load(MinimalPptx.Transitional());
        CustomXmlItem part = presentation.CustomXmlParts.Add("<a/>");
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        var first = new VectorShape { Name = "First" };
        first.AppData.Tags.Add("A", "1");
        shapes.Add(first);
        first.AppData.AddPart(part);
        var group = new ShapeGroup { Name = "Group" };
        var inner = new VectorShape { Name = "Inner" };
        inner.AppData.Tags.Add("B", "2");
        group.Shapes.Add(inner);
        shapes.Add(group);
        inner.AppData.AddPart(part);

        using Presentation again = Load(Save(presentation));

        Assert.AreEqual("1", Find(again, "First").AppData.Tags["A"]);
        Assert.AreEqual("2", Find(again, "Inner").AppData.Tags["B"]);
        Assert.AreSame(again.CustomXmlParts.Single(), Find(again, "First").AppData.Parts.Single());
        Assert.AreSame(again.CustomXmlParts.Single(), Find(again, "Inner").AppData.Parts.Single());
    }

    [TestMethod]
    public void InsertClone_OnTheSamePageAndOnAnother_CopiesTheData()
    {
        using Presentation presentation = Load(Build());
        Shape source = Find(presentation, "Tagged");
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        Shape clone = shapes.InsertCopy(shapes.Count, source);
        clone.Name = "Clone";
        Shape onLayout = presentation.Masters[0].Shapes.Shapes.InsertCopy(0, source);
        onLayout.Name = "Elsewhere";
        clone.AppData.Tags["KEY"] = "changed";

        Assert.AreEqual("1", source.AppData.Tags["KEY"]);
        Assert.AreEqual(3, presentation.CustomXmlParts[0].ReferenceCount);

        using Presentation again = Load(Save(presentation));

        Assert.AreEqual("1", Find(again, "Tagged").AppData.Tags["KEY"]);
        Assert.AreEqual("changed", Find(again, "Clone").AppData.Tags["KEY"]);
        Shape elsewhere = again.Masters[0].Shapes.Shapes.Single(static shape => shape.Name == "Elsewhere");
        Assert.AreEqual("1", elsewhere.AppData.Tags["KEY"]);
        Assert.HasCount(1, elsewhere.AppData.Parts);
    }

    [TestMethod]
    public void Remove_ReleasesTheReferences_AndUndoAndAddBringThemBack()
    {
        using Presentation presentation = Load(Build());
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);
        Shape shape = Find(presentation, "Tagged");
        CustomXmlItem part = presentation.CustomXmlParts[0];
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;

        Assert.IsTrue(shapes.Remove(shape));
        Assert.AreEqual(0, part.ReferenceCount);
        _ = history.Undo();
        Assert.AreEqual(1, part.ReferenceCount);
        _ = history.Redo();
        Assert.AreEqual(0, part.ReferenceCount);
        shapes.Add(shape);

        Assert.AreEqual(1, part.ReferenceCount);
        Assert.AreSame(part, shape.AppData.Parts.Single());
    }

    [TestMethod]
    public void Add_AfterThePartWasRemoved_DropsTheReference()
    {
        using Presentation presentation = Load(Build());
        Shape shape = Find(presentation, "Tagged");
        ShapeList shapes = presentation.Slides[0].Shapes.Shapes;
        _ = shapes.Remove(shape);
        presentation.CustomXmlParts[0].Remove();
        shapes.Add(shape);

        Assert.IsEmpty(shape.AppData.Parts);
        Assert.HasCount(1, shape.AppData.Tags);
    }

    [TestMethod]
    public void Undo_OfAPartReference_RestoresTheListAndTheCount()
    {
        using Presentation presentation = Load(MinimalPptx.Transitional());
        CustomXmlItem part = presentation.CustomXmlParts.Add("<a/>");
        var shape = new VectorShape();
        presentation.Slides[0].Shapes.Shapes.Add(shape);
        PresentationHistory history = presentation.EnableHistory(HistoryOptions.Default);

        shape.AppData.AddPart(part);
        _ = history.Undo();

        Assert.IsEmpty(shape.AppData.Parts);
        Assert.AreEqual(0, part.ReferenceCount);
        _ = history.Redo();
        Assert.AreSame(part, shape.AppData.Parts.Single());
        part.Remove();
        Assert.IsEmpty(shape.AppData.Parts);
        _ = history.Undo();
        Assert.AreSame(part, shape.AppData.Parts.Single());
        Assert.AreEqual(1, part.ReferenceCount);
    }

    [TestMethod]
    public void AddPart_ShapeInNoPresentation_IsRefused()
    {
        using var presentation = Presentation.Create();
        CustomXmlItem part = presentation.CustomXmlParts.Add("<a/>");

        _ = Assert.ThrowsExactly<ArgumentException>(() => new VectorShape().AppData.AddPart(part));
        Assert.AreEqual(0, part.ReferenceCount);
    }

    [TestMethod]
    public void Save_TagsAddedToAShapeOfAnAlternateContentBlock_AreKept()
    {
        const string Block = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\">"
            + "<mc:Choice Requires=\"p14\">" + Tagged + "</mc:Choice><mc:Fallback>" + Tagged + "</mc:Fallback></mc:AlternateContent>";
        using Presentation presentation = Load(Build(Block));
        Find(presentation, "Tagged").AppData.Tags.Add("MORE", "x");

        using Presentation again = Load(Save(presentation));

        PowerSharp.AppData data = Find(again, "Tagged").AppData;
        Assert.AreEqual("1", data.Tags["KEY"]);
        Assert.AreEqual("x", data.Tags["MORE"]);
    }

    private const string Tagged = "<p:sp><p:nvSpPr><p:cNvPr id=\"7\" name=\"Tagged\"/><p:cNvSpPr/><p:nvPr><p:custDataLst><p:custData r:id=\"rId85\"/><p:tags r:id=\"rId84\"/></p:custDataLst></p:nvPr></p:nvSpPr>"
        + "<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr></p:sp>";

    // A deck whose slide holds the shape with one tag and one custom XML item.
    private static byte[] Build(string shape = Tagged)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        var changed = new OpcPart(slide.PartName, slide.ContentType, slide.Xml!.Replace("</p:spTree>", shape + "</p:spTree>", StringComparison.Ordinal));
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        _ = changed.AddRelationship(Relationships + "tags", "../tags/tag1.xml", id: "rId84");
        _ = changed.AddRelationship(Relationships + "customXml", "../../customXml/item1.xml", id: "rId85");
        builder.Parts[builder.Parts.IndexOf(slide)] = changed;
        _ = builder.AddPart("/ppt/tags/tag1.xml", "application/vnd.openxmlformats-officedocument.presentationml.tags+xml", $"<p:tagLst xmlns:p=\"{P}\"><p:tag name=\"KEY\" val=\"1\"/></p:tagLst>");
        _ = builder.AddPart("/customXml/item1.xml", "application/xml", "<data/>");
        return builder.Build();
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Shape Find(Presentation presentation, string name)
    {
        return presentation.Slides[0].Shapes.Descendants().Single(shape => shape.Name == name);
    }

    private static string[] Names(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return [.. zip.Entries.Select(static entry => entry.FullName).Order(StringComparer.Ordinal)];
    }

    [TestMethod]
    public void Save_ShapeWithTagsMoved_KeepsTheListAndTheTagsPart()
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts.Single(static part => part.PartName == MinimalPptx.SlidePartName);
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"7\" name=\"Tagged\"/><p:cNvSpPr/><p:nvPr><p:custDataLst><p:tags r:id=\"rId84\"/></p:custDataLst></p:nvPr></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr></p:sp>";
        var changed = new OpcPart(slide.PartName, slide.ContentType, slide.Xml!.Replace("</p:spTree>", Shape + "</p:spTree>", StringComparison.Ordinal));
        foreach (OpcRelationship relationship in slide.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        _ = changed.AddRelationship(Relationships + "tags", "../tags/tag1.xml", id: "rId84");
        builder.Parts[builder.Parts.IndexOf(slide)] = changed;
        _ = builder.AddPart("/ppt/tags/tag1.xml", "application/vnd.openxmlformats-officedocument.presentationml.tags+xml", $"<p:tagLst xmlns:p=\"{P}\"><p:tag name=\"KEY\" val=\"1\"/></p:tagLst>");
        using var presentation = Presentation.Load(new MemoryStream(builder.Build(), writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        Shape tagged = presentation.Slides[0].Shapes.Shapes.Single(static shape => shape.Name == "Tagged");
        tagged.Transform = new DeclaredTransform(new Point2D(new Length(10), new Length(20)), null, null, null, null);

        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        using var zip = new ZipArchive(new MemoryStream(output.ToArray()), ZipArchiveMode.Read);
        XDocument saved = Read(zip, MinimalPptx.SlidePartName.TrimStart('/'));
        XElement list = saved.Descendants(XName.Get("sp", P)).Single(static sp => sp.Descendants(XName.Get("cNvPr", P)).Single().Attribute("name")!.Value == "Tagged").Descendants(XName.Get("custDataLst", P)).Single();
        string id = list.Element(XName.Get("tags", P))!.Attribute(XName.Get("id", Relationships.TrimEnd('/')))!.Value;
        XDocument links = Read(zip, "ppt/slides/_rels/" + Path.GetFileName(MinimalPptx.SlidePartName) + ".rels");
        Assert.AreEqual(Relationships + "tags", links.Root!.Elements().Single(element => element.Attribute("Id")!.Value == id).Attribute("Type")!.Value);
        Assert.AreEqual("KEY", Read(zip, "ppt/tags/tag1.xml").Root!.Elements().Single().Attribute("name")!.Value);
    }

    private static XDocument Read(ZipArchive zip, string name)
    {
        using Stream stream = zip.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }
}
