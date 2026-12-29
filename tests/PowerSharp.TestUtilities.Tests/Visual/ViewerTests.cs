// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.Testing.Tests.Visual;

/// <summary>Tests of <see cref="ViewerProgram"/> and <see cref="ViewerReport"/>, with which the exporters are compared in other viewers (T27.24.01, T28.12.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ViewerTests
{
    public required TestContext TestContext { get; set; }

    [TestMethod]
    public void Find_TakesTheNamedProgramThenThePath()
    {
        using var folder = new TestTempDirectory();
        string program = Path.Combine(folder.Path, OperatingSystem.IsWindows() ? "viewer.exe" : "viewer");
        File.WriteAllText(program, "");
        string search = string.Join(Path.PathSeparator, Path.Combine(folder.Path, "missing"), folder.Path);

        Assert.AreEqual("named", ViewerProgram.Find("named", search, "viewer")?.Path);
        Assert.AreEqual(program, ViewerProgram.Find(" ", search, "viewer")?.Path);
        Assert.IsNull(ViewerProgram.Find(null, search, "other"));
        Assert.IsNull(ViewerProgram.Find(null, null, "viewer"));
    }

    [TestMethod]
    public void Require_WithoutTheProgram_IsInconclusive()
    {
        AssertInconclusiveException exception = Assert.ThrowsExactly<AssertInconclusiveException>(static () => ViewerProgram.Require("POWERSHARP_NO_SUCH_VIEWER", "no-such-viewer"));

        Assert.Contains("POWERSHARP_NO_SUCH_VIEWER", exception.Message);
    }

    // A named program that is not there is a mistake of the setup, which must not pass as "not installed".
    [TestMethod]
    public async Task RunAsync_OfAMissingProgram_Fails()
    {
        using var folder = new TestTempDirectory();
        var program = new ViewerProgram(Path.Combine(folder.Path, "missing"));

        _ = await Assert.ThrowsExactlyAsync<AssertFailedException>(() => program.RunAsync([], TestContext.CancellationToken));
    }

    [TestMethod]
    public void OpenXps_GetsARelationshipThatMuPdfRecognizes()
    {
        const string Ns = "http://schemas.openxmlformats.org/package/2006/relationships";
        const string Open = "http://schemas.openxps.org/oxps/v1.0/fixedrepresentation";
        const string Ms = "http://schemas.microsoft.com/xps/2005/06/fixedrepresentation";
        byte[] package = Package($"<Relationships xmlns='{Ns}'><Relationship Id='R1' Type='{Open}' Target='/FixedDocSeq.fdseq'/></Relationships>");

        using var zip = new ZipArchive(new MemoryStream(MuPdfXps.Recognizable(package)));
        using Stream content = zip.GetEntry("_rels/.rels")!.Open();
        var relationships = XDocument.Load(content).Root!.Elements(XName.Get("Relationship", Ns)).ToList();

        Assert.AreEqual(Open + " " + Ms, string.Join(' ', relationships.Select(static item => (string)item.Attribute("Type")!)));
        Assert.AreEqual("/FixedDocSeq.fdseq /FixedDocSeq.fdseq", string.Join(' ', relationships.Select(static item => (string)item.Attribute("Target")!)));
        Assert.HasCount(2, zip.Entries);

        byte[] other = Package($"<Relationships xmlns='{Ns}'><Relationship Id='R1' Type='{Ms}' Target='/FixedDocSeq.fdseq'/></Relationships>");
        Assert.AreSame(other, MuPdfXps.Recognizable(other));
    }

    // 120 x 88 points are 160 x 117.33 units of 1/96 inch, of which MuPDF draws 160 x 117: 731.25 pixels at 600 DPI.
    [TestMethod]
    [DataRow(120d, 88d, 600, 1000, 734, 1000, 732)]
    [DataRow(960d, 540d, 150, 2000, 1125, 2000, 1125)]
    [DataRow(959.99999d, 540d, 150, 2000, 1125, 2000, 1125)]
    public void Cut_GivesThePageInWholeUnits(double width, double height, int dpi, int drawnWidth, int drawnHeight, int expectedWidth, int expectedHeight)
    {
        RgbaImage page = MuPdfXps.Cut(new RgbaImage(drawnWidth, drawnHeight), width, height, dpi);

        Assert.AreEqual((expectedWidth, expectedHeight), (page.Width, page.Height));
    }

    // Without the option the folder of the run is that of the test assembly, where no workflow looks.
    [TestMethod]
    public void Folder_IsThatOfTheCommandLine()
    {
        string folder = Path.GetFullPath("results");

        Assert.AreEqual(folder, TestOutput.Folder(["app.dll", "--filter", "x", "--results-directory", "results"]));
        Assert.AreEqual(folder, TestOutput.Folder(["app.dll", "--results-directory=results"]));
        Assert.AreEqual(folder, TestOutput.Folder(["app.dll", "--results-directory:results"]));
        Assert.IsNull(TestOutput.Folder(["app.dll", "--results-directory-other", "results"]));
        Assert.IsNull(TestOutput.Folder(["app.dll", "--results-directory"]));
        Assert.IsTrue(Path.IsPathFullyQualified(TestOutput.Folder(TestContext)));
    }

    [TestMethod]
    public void Report_JudgesTheMedianAndTheFifthPercentile()
    {
        using var folder = new TestTempDirectory();
        var good = new ViewerReport("Good", Path.Combine(folder.Path, "good"));
        for (int i = 0; i < 20; i++)
        {
            Assert.AreEqual(1d, good.Compare("page " + i, Page(40, 30, 0), Page(41, 29, 0)), 1e-9);
        }

        good.Note("other", "no reason");
        good.AssertLimits();
        string text = good.Write();
        Assert.Contains("20 pages, median 1.0000, fifth percentile 1.0000.", text);
        Assert.Contains("| other | no reason |", text);
        Assert.AreEqual(text, File.ReadAllText(Path.Combine(folder.Path, "good", "ssim.md")));
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(folder.Path, "good"), "*.png"));

        // One bad page of 21 is the fifth percentile by the nearest rank only when there are two of them.
        _ = good.Compare("bad/1", Page(40, 30, 0), Page(40, 30, 255));
        good.AssertLimits();
        _ = good.Compare("bad/2", Page(40, 30, 0), Page(40, 30, 255));
        AssertFailedException failure = Assert.ThrowsExactly<AssertFailedException>(good.AssertLimits);
        Assert.Contains("fifth percentile", failure.Message);
        Assert.IsTrue(File.Exists(Path.Combine(folder.Path, "good", "bad_1.png")));
    }

    [TestMethod]
    public void Report_RefusesAnotherSizeAndNoPages()
    {
        using var folder = new TestTempDirectory();
        var report = new ViewerReport("Empty", folder.Path);

        _ = Assert.ThrowsExactly<AssertFailedException>(() => report.Compare("page", Page(40, 30, 0), Page(42, 30, 0)));
        _ = Assert.ThrowsExactly<AssertFailedException>(report.AssertLimits);
    }

    // Stripes over white, so that a changed picture has another structure.
    private static RgbaImage Page(int width, int height, byte dark)
    {
        var image = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                byte value = x / 4 % 2 == 0 ? dark : (byte)255;
                image[x, y] = (value, value, value, 255);
            }
        }

        return image;
    }

    private static byte[] Package(string relationships)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in ((string, string)[])[("_rels/.rels", relationships), ("FixedDocSeq.fdseq", "<FixedDocumentSequence/>")])
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }
}
