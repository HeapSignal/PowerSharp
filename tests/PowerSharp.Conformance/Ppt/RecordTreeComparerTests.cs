// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Media;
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
