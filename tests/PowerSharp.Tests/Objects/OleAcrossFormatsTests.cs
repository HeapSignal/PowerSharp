// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects;

/// <summary>What a caller gets out of OLE objects after the presentation went through another format.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OleAcrossFormatsTests
{
    private static readonly Rect2D s_bounds = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(3), Length.FromInches(2));

    [TestMethod]
    [Requirement("FR-MED-113")]
    [Requirement("FR-PPT-330")]
    [DataRow(DocumentFormat.Pptx, DocumentFormat.Pptx, "Budget.xlsx")]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Ppt, "Budget.xlsx")]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Pptx, "Budget.xlsx")]
    [DataRow(DocumentFormat.Odp, DocumentFormat.Odp, "object.xlsx")]
    [DataRow(DocumentFormat.Ppt, DocumentFormat.Odp, "object.xlsx")]
    public void NativeDataOfAnEmbeddedWorkbook_IsTheWorkbook(DocumentFormat first, DocumentFormat second, string name)
    {
        byte[] workbook = CreateZip();
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "Budget.xlsx"), s_bounds);
        using var between = Presentation.Load(Save(presentation, first));

        using var loaded = Presentation.Load(Save(between, second));

        OleEmbeddedData data = ((EmbeddedOle)Assert.ContainsSingle(loaded.Slides[0].Shapes.Shapes.OfType<EmbeddedObjectShape>()).Source).Data;
        using Stream stream = data.OpenNativeData();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        CollectionAssert.AreEqual(workbook, copy.ToArray());
        Assert.AreEqual((name, "xlsx"), (data.FileName, data.FileExtension));
    }

    [TestMethod]
    [Requirement("FR-PPT-236")]
    public void LinkToAFile_IsAPathInPptAndAnAddressInPptx()
    {
        const string Address = "file:///C:/My%20Data/100%25%20sure.xlsx";
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddOleObject(new Uri(Address), "Excel.Sheet.12", s_bounds);

        using var binary = Presentation.Load(Save(presentation, DocumentFormat.Ppt));
        Assert.AreEqual("C:/My Data/100% sure.xlsx", GetLink(binary));

        byte[] saved = Save(binary, DocumentFormat.Pptx);
        using var package = Presentation.Load(saved);
        Assert.AreEqual(Address, GetLink(package));
    }

    private static string GetLink(Presentation presentation)
    {
        return ((LinkedOle)presentation.Slides[0].Shapes.Shapes.OfType<EmbeddedObjectShape>().Single().Source).Target.OriginalString;
    }

    private static byte[] CreateZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(zip.CreateEntry("xl/workbook.xml").Open());
            writer.Write("<workbook/>");
        }

        return stream.ToArray();
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format);
        return stream.ToArray();
    }
}
