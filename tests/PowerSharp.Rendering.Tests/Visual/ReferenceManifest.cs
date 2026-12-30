// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Shapes;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Visual;

/// <summary>Checks that the corpus has the pictures of PowerPoint of a deck, whether or not our pages agree with them.</summary>
internal static class ReferenceManifest
{
    /// <summary>
    /// Asserts that there is a picture of every slide and that something is drawn at the place of every shape. PowerPoint draws nothing for the shapes that <paramref name="blank"/> names.
    /// </summary>
    public static void AssertHasEveryShape(VisualFixture fixture, params string[] blank)
    {
        VisualFixture.Entry entry = VisualFixture.Entries().Single(entry => entry.Name == fixture.Name);
        string? tag = entry.Reference ?? entry.Recorded;
        Assert.IsNotNull(tag, fixture.Name + " has no pictures of PowerPoint.");
        using Presentation deck = fixture.Load();
        Assert.HasCount(entry.Pages, deck.Slides);
        List<string> empty = [];
        for (int page = 1; page <= entry.Pages; page++)
        {
            RgbaImage picture = ExpectedPictures.Decode(PowerPointRenders.ReferencePng(tag, page));
            Assert.AreEqual(PowerPointRenders.Width, picture.Width, string.Create(CultureInfo.InvariantCulture, $"{fixture.Name}, slide {page}"));
            foreach (Shape shape in VisualFixture.Shapes(deck, page))
            {
                (int x, int y, int width, int height) = fixture.Area(deck, shape, picture);
                if (picture.Crop(x, y, width, height).Pixels.Chunk(4).All(static pixel => pixel[0] > 250 && pixel[1] > 250 && pixel[2] > 250))
                {
                    empty.Add(shape.Name);
                }
            }
        }

        CollectionAssert.AreEquivalent(blank, empty, string.Join(", ", empty));
    }
}
