// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>The records for PowerPoint 2007 and later are read back, and stay as they were while nothing changes (T22.21.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RoundTripWriterTests
{
    private static readonly RecordType[] s_payloads =
    [
        RecordType.RoundTripTheme12Atom, RecordType.RoundTripColorMapping12Atom, RecordType.RoundTripOArtTextStyles12Atom, RecordType.RoundTripContentMasterInfo12Atom,
        RecordType.RoundTripNotesMasterTextStyles12Atom, RecordType.RoundTripCustomTableStyles12Atom,
    ];

    [TestMethod]
    [Requirement("FR-PPT-290")]
    [TestCategory(TestCategories.Integration)]
    [DataRow("ppt-basic")]
    [DataRow("ppt-round-trip")]
    [DataRow("ppt-review")]
    public void PayloadsOfAnUnchangedDeck_AreWrittenAsTheyWere(string name)
    {
        using Presentation presentation = PptCorpus.Load(name);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord[] source = WrittenPpt.ReadCorpus(name);
        foreach (RecordType type in s_payloads)
        {
            byte[][] before = [.. Payloads(source, type)];
            byte[][] after = [.. Payloads(written.Records, type)];

            // A deck without content masters gets them.
            Assert.IsGreaterThanOrEqualTo(before.Length, after.Length, type.ToString());
            int kept = before.Count(payload => after.Any(item => item.AsSpan().SequenceEqual(payload)));
            Assert.AreEqual(before.Length, kept, type.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    public void ChangedTheme_IsWrittenAnew_AndTheRestStays()
    {
        using Presentation presentation = PptCorpus.Load("ppt-basic");
        presentation.Masters[0].Theme.Colors.Accent1 = ColorSpec.FromHex("123456");

        var written = WrittenPpt.Write(presentation);

        byte[] theme = Payloads(WrittenPpt.ReadCorpus("ppt-basic"), RecordType.RoundTripTheme12Atom).First();
        Assert.IsFalse(Payloads(written.MainMasters, RecordType.RoundTripTheme12Atom).Any(item => item.AsSpan().SequenceEqual(theme)));
        Assert.AreEqual(ColorSpec.FromHex("123456"), written.Presentation.Masters[0].Theme.Colors.Accent1);
        byte[] styles = Payloads(WrittenPpt.ReadCorpus("ppt-basic"), RecordType.RoundTripOArtTextStyles12Atom).First();
        Assert.IsTrue(Payloads(written.MainMasters, RecordType.RoundTripOArtTextStyles12Atom).All(item => item.AsSpan().SequenceEqual(styles)));
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void HeaderAndFooterDefaults_AreReadBack()
    {
        using var presentation = Presentation.Create();
        var flags = new HeaderFooterFlags(SlideNumber: true, Header: false, Footer: true, DateTime: false);
        presentation.Masters[0].HeaderFooter = flags;
        SlideLayout layout = presentation.Masters[0].Layouts[1];
        layout.HeaderFooter = flags with { Footer = false };

        var written = WrittenPpt.Write(presentation);
        Assert.AreEqual(layout.HeaderFooter, written.Presentation.Masters[0].Layouts[1].HeaderFooter);
        Assert.IsFalse(Payloads(written.MainMasters, RecordType.RoundTripContentMasterInfo12Atom).Any(static item => Content(item).Contains("<p:hf", StringComparison.Ordinal)), "PowerPoint says it in the tag only.");

        // PowerPoint refuses the record outside the tag.
        Assert.IsFalse(written.MainMasters[0].Has(RecordType.RoundTripHeaderFooterDefaults12Atom));
        Assert.AreEqual(0x0A, written.MainMasters[0].Tag("___PPT12").Single().Body.Single());
        Assert.AreEqual(flags, written.Presentation.Masters[0].HeaderFooter);
        Assert.IsEmpty(WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false }).MainMasters[0].Tag("___PPT12"));
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void TableStyles_AreReadBack()
    {
        using var presentation = Presentation.Create();
        TableStyle style = presentation.TableStyles.AddCustom("Harbor");

        var written = WrittenPpt.Write(presentation);

        Assert.AreEqual("Harbor", written.Presentation.TableStyles.Single(item => item.StyleId == style.StyleId).Name);
        Assert.AreEqual(presentation.TableStyles.DefaultStyleId, written.Presentation.TableStyles.DefaultStyleId);
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void OverridesOfAPage_AreReadBack()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var colors = new ThemeColors { Name = "Own", Accent1 = ColorSpec.FromHex("AB12CD") };
        slide.ThemeOverride = new ThemeOverride { Colors = colors };
        slide.ColorMapOverride = new ColorMap { Background1 = ThemeColorSlot.Dark1, Text1 = ThemeColorSlot.Light1 };

        Slide again = WrittenPpt.Write(presentation).Presentation.Slides[0];

        Assert.AreEqual(ColorSpec.FromHex("AB12CD"), again.ThemeOverride!.Colors!.Accent1);
        Assert.AreEqual((ThemeColorSlot.Dark1, ThemeColorSlot.Light1), (again.ColorMapOverride!.Background1, again.ColorMapOverride.Text1));
    }

    // PowerPoint drops a layout that has a p:extLst and makes a blank one of it, so the name and the placeholders of the layout were gone.
    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void LayoutOfAContentMaster_HasNoExtensionList()
    {
        const string Extension = "<p:extLst><p:ext uri=\"{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}\"><p14:creationId xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" val=\"5\"/></p:ext></p:extLst>";
        using var pptx = new MemoryStream();
        using (var created = Presentation.Create())
        {
            created.Save(pptx, DocumentFormat.Pptx);
        }

        using (var package = new ZipArchive(pptx, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = package.GetEntry("ppt/slideLayouts/slideLayout1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            Assert.Contains("</p:cSld>", xml);
            using Stream output = entry.Open();
            output.SetLength(0);
            output.Write(Encoding.UTF8.GetBytes(xml.Replace("</p:cSld>", Extension + "</p:cSld>", StringComparison.Ordinal)));
        }

        using var presentation = Presentation.Load(pptx.ToArray());
        string? name = presentation.Masters[0].Layouts[0].Name;

        var written = WrittenPpt.Write(presentation);

        foreach (byte[] payload in Payloads(written.Records, RecordType.RoundTripContentMasterInfo12Atom))
        {
            using var layout = new ZipArchive(new MemoryStream(payload));
            using var part = new StreamReader(layout.GetEntry("drs/slideLayouts/slideLayout1.xml")!.Open());
            Assert.DoesNotContain("<p:extLst", part.ReadToEnd());
        }

        Assert.AreEqual(name, written.Presentation.Masters[0].Layouts[0].Name);
    }

    [TestMethod]
    [Requirement("FR-PPT-327")]
    public void Timing_IsReadFromItsXml()
    {
        // The accumulation has no place in the binary records.
        Presentation presentation = TimingRoundTrip.Create(
            "<p:set><p:cBhvr accumulate='always'><p:cTn id='2' dur='500'/><p:tgtEl><p:spTgt spid='SHAPE'/></p:tgtEl><p:attrNameLst><p:attrName>ppt_x</p:attrName></p:attrNameLst></p:cBhvr>"
            + "<p:to><p:strVal val='visible'/></p:to></p:set>");

        var with = WrittenPpt.Write(presentation);
        var without = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false });

        Assert.AreEqual(TimingRoundTrip.Describe(presentation)[0], TimingRoundTrip.Describe(with.Presentation)[0]);
        Assert.IsTrue(with.Slides[0].Has(RecordType.RoundTripAnimationHashAtom12Atom));
        Assert.DoesNotContain("accumulate", TimingRoundTrip.Describe(without.Presentation)[0]);
        Assert.IsFalse(without.Slides[0].Has(RecordType.RoundTripAnimationAtom12Atom));
    }

    [TestMethod]
    [Requirement("FR-PPT-332")]
    public void SavingTwice_GivesTheSameBytes()
    {
        using Presentation presentation = PptCorpus.Load("ppt-animation");

        CollectionAssert.AreEqual(WrittenPpt.Write(presentation).File, WrittenPpt.Write(presentation).File);
    }

    private static string Content(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        return string.Concat(zip.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(static entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        }));
    }

    private static IEnumerable<byte[]> Payloads(WrittenRecord[] records, RecordType type)
    {
        return records.SelectMany(static record => record.Children).Where(record => record.Type == type).Select(static record => record.Body);
    }
}
