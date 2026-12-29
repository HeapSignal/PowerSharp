// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Objects;

/// <summary>Pens and highlighters, and the pictures that audio and embedded objects show, beside those of PowerPoint (T15.22.01).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-MED-009")]
public sealed class ObjectReferenceTests
{
    internal static readonly VisualFixture Ink = new("ink", "Objects", CreateInk, 0.95) { Scope = ScoreScope.Shape, Margin = 12, HasExpectedPictures = false };

    internal static readonly VisualFixture Posters = new("object-posters", "Objects", CreatePosters, 0.95) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false };

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Ink_LooksAsInPowerPoint()
    {
        Ink.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Posters_LookAsInPowerPoint()
    {
        Posters.AssertLooksAsInPowerPoint(TestContext);
    }

    private static Presentation CreateInk()
    {
        var deck = Presentation.Create();
        Slide slide = AddSlide(deck);
        _ = AddText(slide, VisualFixture.Label + " text", 40, 400, 880, 90, "Text below a highlighter", 40, frame: false);
        (string Name, double Width, double Height, InkTip Tip, bool Highlighter, bool Pressure, double Transparency, InkEffect Effect)[] pens =
        [
            ("pen 1", 1, 1, InkTip.Ellipse, false, false, 0, InkEffect.None),
            ("pen 4", 4, 4, InkTip.Ellipse, false, false, 0, InkEffect.None),
            ("pen 10", 10, 10, InkTip.Ellipse, false, false, 0, InkEffect.None),
            ("pressure 8", 8, 8, InkTip.Ellipse, false, true, 0, InkEffect.None),
            ("flat tip 4 x 12", 4, 12, InkTip.Rectangle, false, false, 0, InkEffect.None),
            ("half clear 8", 8, 8, InkTip.Ellipse, false, false, 50, InkEffect.None),
            ("highlighter 6 x 18", 6, 18, InkTip.Rectangle, true, false, 0, InkEffect.None),
            ("galaxy", 10, 10, InkTip.Ellipse, false, false, 0, InkEffect.Galaxy),
            ("gold", 10, 10, InkTip.Ellipse, false, false, 0, InkEffect.Gold),
        ];
        for (int i = 0; i < pens.Length; i++)
        {
            (string name, double width, double height, InkTip tip, bool highlighter, bool pressure, double transparency, InkEffect effect) = pens[i];
            double x = 40 + (i % 3 * 300);
            double y = 40 + (i / 3 * 120);
            AddLabel(slide, x, y - 26, 240, name);
            InkPen brush = new(
                null, highlighter ? Rgb(0xFF, 0xF0, 0x20) : Blue, Length.FromPoints(width), Length.FromPoints(height), tip, Ratio.FromPercent(transparency), highlighter, !pressure, false, true, effect, null);
            InkPoint[] points = [.. Enumerable.Range(0, 41).Select(step => new InkPoint(Length.FromPoints(x + (step * 5.5)), Length.FromPoints(y + 30 + (26 * Math.Sin(step / 5.0))), pressure ? (float)(0.15 + (0.8 * step / 40)) : null, null))];
            slide.Shapes.Shapes.AddInk([new InkStroke(null, brush, points, null, null)]).Name = name;
        }

        return deck;
    }

    private static Presentation CreatePosters()
    {
        var deck = Presentation.Create();
        ImageReference poster = deck.Images.Add(CreatePoster()).Reference;
        Slide slide = AddSlide(deck);
        AddLabel(slide, 60, 40, 200, "audio with a picture");
        slide.Shapes.Shapes.AddAudio(CreateSound(), Bounds(60, 60, 200, 150), "audio/wav", poster).Name = "audio";
        AddLabel(slide, 360, 40, 200, "embedded file with a picture");
        slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("Some text."u8.ToArray(), "notes.txt"), Bounds(360, 60, 200, 150), PowerSharp.Formatting.Fill.Picture(poster)).Name = "object";
        return deck;
    }

    private static byte[] CreatePoster()
    {
        using var image = RasterImage.Create(120, 90, PixelFormat.Rgba32);
        for (int y = 0; y < 90; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < 120; x++)
            {
                bool inside = ((x - 60) * (x - 60)) + ((y - 45) * (y - 45)) < 900;
                (row[x * 4], row[(x * 4) + 1], row[(x * 4) + 2], row[(x * 4) + 3]) = inside ? ((byte)0xF0, (byte)0xC0, (byte)0x30, (byte)255) : ((byte)(40 + x), (byte)(60 + y), (byte)0x90, (byte)255);
            }
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new PngEncoderOptions(PngColorMode.Rgb));
        return stream.ToArray();
    }

    // A tenth of a second of silence: 8,000 samples a second of 8 bits.
    private static byte[] CreateSound()
    {
        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + 800);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(8000);
        writer.Write((short)1);
        writer.Write((short)8);
        writer.Write("data"u8);
        writer.Write(800);
        byte[] silence = [.. Enumerable.Repeat((byte)128, 800)];
        writer.Write(silence);
        return stream.ToArray();
    }
}
