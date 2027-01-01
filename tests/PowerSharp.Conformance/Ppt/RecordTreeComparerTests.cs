// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Ppt;

/// <summary>What the comparison of PPT files takes for the same, and what is still a difference beside it (TR-PPT-002).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPT-002")]
public sealed class RecordTreeComparerTests
{
    /// <summary>The deck has a sound without data, which no save writes, and one with data.</summary>
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void SoundWithoutData_IsNoDifference_ButOneWithDataIs(bool isSilent, bool isSame)
    {
        byte[] input = Input("team-authored/ppt-animation-legacy");
        using var presentation = Presentation.Load(input);
        if (isSilent)
        {
            foreach (Slide slide in presentation.Slides)
            {
                foreach (MediaShape frame in slide.Shapes.Descendants().OfType<MediaShape>().ToArray())
                {
                    _ = frame.ParentCollection!.Remove(frame);
                }
            }
        }

        Assert.AreEqual(isSame, RecordTreeComparer.Compare(input, Save(presentation)).Count == 0);
    }

    /// <summary>The table of the shape numbers may lose what belongs to no drawing, but not the numbers of a drawing.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NumbersOfNoDrawing_AreNoDifference_ButASlideLessIs(bool removesSlide)
    {
        byte[] input = Input("team-authored/ppt-animation-builds");
        using var presentation = Presentation.Load(input);
        if (removesSlide)
        {
            presentation.Slides.RemoveAt(presentation.Slides.Count - 1);
        }

        IReadOnlyList<RecordDifference> differences = RecordTreeComparer.Compare(input, Save(presentation));

        Assert.AreEqual(removesSlide, differences.Any(static difference => difference.Path.Contains("OfficeArtFDGGBlock", StringComparison.Ordinal)));
        Assert.AreEqual(removesSlide, differences.Count > 0);
    }

    /// <summary>A connector without shapes at its ends needs no rule; one with a shape does.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ConnectorRule_WithoutShapes_IsNoDifference_ButALostEndIs(bool hasEnd)
    {
        using var presentation = Presentation.Create();
        ShapeList shapes = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes;
        VectorShape box = shapes.AddGeometry(PresetShape.Rectangle, new Rect2D(Point2D.Zero, new Size2D(Length.FromCentimeters(2), Length.FromCentimeters(2))));
        Connector connector = shapes.AddLine(Point2D.Zero, new Point2D(Length.FromCentimeters(5), Length.FromCentimeters(5)));
        byte[] free = Save(presentation);
        if (hasEnd)
        {
            connector.Start = new ConnectionEnd(box.Id, 0);
        }

        Assert.AreEqual(hasEnd, RecordTreeComparer.Compare(free, Save(presentation)).Any(static difference => difference.Path.Contains("OfficeArtSolverContainer", StringComparison.Ordinal)));
    }

    /// <summary>A Boolean of a group counts only with its use bit (FR-PPT-138): LibreOffice writes values without it for extruded shapes.</summary>
    [TestMethod]
    [DataRow("BF02 0B000E00", "BF02 0A000E00", true, DisplayName = "the light on the front face, which has no use bit")]
    [DataRow("FF02 1E000700", "FF02 06000700", true, DisplayName = "the axes of the rotation, which have no use bit")]
    [DataRow("BF02 0B000F00", "BF02 0A000F00", false, DisplayName = "the light on the front face with its use bit")]
    [DataRow("FF02 1E001F00", "FF02 06001F00", false, DisplayName = "the axes of the rotation with their use bits")]
    public void Boolean_WithoutItsUseBit_IsNoDifference(string first, string second, bool isSame)
    {
        Assert.AreEqual(isSame, Table(first).AsSpan().SequenceEqual(Table(second)));

        static byte[] Table(string entry)
        {
            var shape = new RecordTreeComparer.Node(0xF004, 0, [], []);
            shape.Children.Add(new RecordTreeComparer.Node(0xF00B, 1, Convert.FromHexString(entry.Replace(" ", string.Empty, StringComparison.Ordinal)), []));
            PropertyTable.Normalize(shape);
            return shape.Children[0].Data;
        }
    }

    private static byte[] Input(string id)
    {
        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        return file.ReadAllBytes();
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt);
        return output.ToArray();
    }
}
