// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Objects;
using static PowerSharp.Rendering.Tests.Visual.Drawing;

namespace PowerSharp.Rendering.Tests.Visual.Objects;

/// <summary>
/// Pens and highlighters, the pictures that audio and embedded objects show, objects without a picture, zooms, and diagrams of Office 2003, beside those of PowerPoint (T15.22.01); and the
/// textures of ink effects (T15.15.06). <c>corpus/visual/objects/README.md</c> has the list.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-MED-009")]
public sealed class ObjectReferenceTests
{
    internal static readonly VisualFixture Ink = new("ink", "Objects", static () => CreateInk(withEffects: true), 0.95) { Scope = ScoreScope.Shape, Margin = 12, HasExpectedPictures = false };

    internal static readonly VisualFixture Posters = new("object-posters", "Objects", CreatePosters, 0.95) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false };

    internal static readonly VisualFixture Placeholders = new("object-placeholders", "Objects", CreatePlaceholders, 0.95) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false };

    internal static readonly VisualFixture Zooms = new("object-zooms", "Objects", CreateZooms, 0.95)
    {
        Scope = ScoreScope.Shape,
        Margin = 4,
        HasExpectedPictures = false,
    };

    internal static readonly VisualFixture LegacyDiagrams = new("legacy-diagrams", "Objects", CreateLegacyDiagrams, 0.95) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false };

    /// <summary>
    /// The effects of pens. The task asks for 0.85, because no texture of PowerPoint may be copied. PowerPoint 2019 (16.0 build 20729) draws each stroke in the plain color of its brush: a reference
    /// of the textures needs Microsoft 365.
    /// </summary>
    internal static readonly VisualFixture InkEffects = new("ink-effects", "Objects", static () => CreateInkEffects(withEffects: true), 0.85) { Scope = ScoreScope.Shape, Margin = 4, HasExpectedPictures = false };

    internal static readonly IReadOnlyList<VisualFixture> Fixtures = [Ink, Posters, Placeholders, Zooms, LegacyDiagrams, InkEffects];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Ink_LooksAsInPowerPoint()
    {
        VisualFixture fixture = HasTextures(Ink) ? Ink : Ink with { Create = static () => CreateInk(withEffects: false) };
        fixture.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Posters_LookAsInPowerPoint()
    {
        Posters.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Placeholders_LookAsInPowerPoint()
    {
        Placeholders.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Zooms_LookAsInPowerPoint()
    {
        Zooms.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void LegacyDiagrams_LookAsInPowerPoint()
    {
        LegacyDiagrams.AssertLooksAsInPowerPoint(TestContext);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("RR-MED-012")]
    public void InkEffects_LookAsInPowerPoint()
    {
        if (HasTextures(InkEffects))
        {
            InkEffects.AssertLooksAsInPowerPoint(TestContext);
            return;
        }

        (InkEffects with { Create = static () => CreateInkEffects(withEffects: false), MinimumSsim = Ink.MinimumSsim }).AssertLooksAsInPowerPoint(TestContext);
        Assert.Inconclusive("ink-effects: the strokes have the places and widths of PowerPoint's, but this PowerPoint draws every effect in the plain color of its brush, so nothing was compared with a texture. That needs Microsoft 365.");
    }

    // A PowerPoint without ink effects draws the color of the brush at every point of a stroke.
    private static bool HasTextures(VisualFixture fixture)
    {
        using Presentation deck = fixture.Load();
        (_, RgbaImage expected, _) = fixture.PowerPointPages(deck)[0];
        double scale = expected.Width / deck.DeckSize.Width.ToPoints();
        ReadOnlySpan<byte> plain = [0x3C, 0x78, 0xB8]; // Blue
        foreach (InkShape ink in deck.Slides[0].Shapes.Shapes.OfType<InkShape>().Where(static ink => ink.Traces[0].Brush.Effect != InkEffect.None))
        {
            ShapePlacement frame = ink.GetEffectiveFrame().Value;
            InkPoint first = ink.Traces[0].Points[0];
            foreach (InkPoint point in ink.Traces[0].Points)
            {
                // The leftmost point is the first one, and the highest one lies on the top edge of the frame.
                int x = (int)((frame.Offset.X + (point.X - first.X)).ToPoints() * scale);
                int y = (int)((frame.Offset.Y + (point.Y - ink.Traces[0].Points.Min(static other => other.Y))).ToPoints() * scale);
                ReadOnlySpan<byte> pixel = expected.Pixels.AsSpan(((y * expected.Width) + x) * 4, 3);
                for (int channel = 0; channel < 3; channel++)
                {
                    if (Math.Abs(pixel[channel] - plain[channel]) > 2)
                    {
                        return true;
                    }
                }
            }
        }

        return false;
    }

    private static Presentation CreateInk(bool withEffects)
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
                null, highlighter ? Rgb(0xFF, 0xF0, 0x20) : Blue, Length.FromPoints(width), Length.FromPoints(height), tip, Ratio.FromPercent(transparency), highlighter, !pressure, false, true, withEffects ? effect : InkEffect.None, null);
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
        slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("Some text."u8.ToArray(), "notes.txt"), Bounds(360, 60, 200, 150), Fill.Picture(poster)).Name = "object";
        return deck;
    }

    // Objects that bring no picture: what stands in for one is the program's own.
    private static Presentation CreatePlaceholders()
    {
        var deck = Presentation.Create();
        Slide slide = AddSlide(deck);
        AddLabel(slide, 60, 40, 200, "audio without a picture");
        slide.Shapes.Shapes.AddAudio(CreateSound(), Bounds(60, 60, 120, 120), "audio/wav").Name = "audio";
        AddLabel(slide, 360, 40, 200, "embedded file without a picture");
        slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("Some text."u8.ToArray(), "notes.txt"), Bounds(360, 60, 200, 150)).Name = "object";
        AddLabel(slide, 660, 40, 200, "video without a poster");
        slide.Shapes.Shapes.AddVideo(File.ReadAllBytes(RepositoryFiles.Path("tests/PowerSharp.Conformance/PowerPoint/Media/tiny.mp4")), Bounds(660, 60, 240, 135), "video/mp4").Name = "video";
        return deck;
    }

    // The zooms of the first slide show the slides behind it: their own pictures, a chosen one, and one with a frame and without the background.
    private static Presentation CreateZooms()
    {
        var deck = Presentation.Create();

        // PowerPoint for Windows draws no preview of its own at an export: a zoom without a stored image shows an error text.
        deck.ZoomImageRenderer = ZoomImageRenderer.Instance;
        Slide slide = AddSlide(deck);
        Slide[] targets = [AddSlide(deck), AddSlide(deck), AddSlide(deck)];
        ColorSpec[] colors = [Blue, Orange, Green];
        for (int i = 0; i < targets.Length; i++)
        {
            targets[i].Background.Properties = new BackgroundProperties(Fill.Solid(Pale));
            _ = AddShape(targets[i], "box", PresetShape.Ellipse, 280, 90, 400, 360, colors[i]);
        }

        Section first = deck.Sections.Add("Start", slide);
        Section second = deck.Sections.Add("Two", targets[1]);
        Section third = deck.Sections.Add("Three", targets[2]);
        ShapeList shapes = slide.Shapes.Shapes;
        AddLabel(slide, 40, 30, 240, "slide zoom");
        shapes.AddSlideZoom(targets[0], Bounds(40, 50, 256, 144)).Name = "slide";
        AddLabel(slide, 340, 30, 240, "slide zoom with a cover");
        SlideZoomShape cover = shapes.AddSlideZoom(targets[0], Bounds(340, 50, 256, 144));
        cover.Name = "cover";
        cover.ImageKind = ZoomImageKind.Cover;
        cover.Image = Fill.Picture(deck.Images.Add(CreatePoster()).Reference, new StretchMode(null));
        AddLabel(slide, 340, 210, 240, "slide zoom with tiles");
        SlideZoomShape tiles = shapes.AddSlideZoom(targets[0], Bounds(340, 226, 256, 144));
        tiles.Name = "tiles";
        tiles.ImageKind = ZoomImageKind.Cover;
        tiles.Image = Fill.Picture(deck.Images.Add(CreatePoster()).Reference);
        AddLabel(slide, 640, 30, 240, "section zoom with a line, no background");
        SectionZoomShape section = shapes.AddSectionZoom(second, Bounds(640, 50, 256, 144));
        section.Name = "section";
        section.ShowBackground = false;
        section.FrameFormat.Line = Line(4);
        AddLabel(slide, 40, 380, 240, "summary zoom");
        shapes.AddSummaryZoom([first, second, third], Bounds(40, 396, 856, 130)).Name = "summary";
        return deck;
    }

    // ECMA-376 Part 4: a frame names a group of the VML part by its ID, and `editas` says which diagram it is. No PowerPoint since 2007 makes one, so the markup is written by hand.
    private static Presentation CreateLegacyDiagrams()
    {
        const string Oval = "<v:oval id=\"_x0000_s{0}1\" style=\"position:absolute;left:{1};top:{2};width:{3};height:{4}\" fillcolor=\"{5}\" strokecolor=\"#303038\"/>";
        const string Rect = "<v:rect id=\"_x0000_s{0}1\" style=\"position:absolute;left:{1};top:{2};width:{3};height:{4}\" fillcolor=\"{5}\" strokecolor=\"#303038\"/>";
        (string Kind, string Content)[] diagrams =
        [
            ("orgchart", Item(Rect, 10, 1500, 0, 1000, 600, "#3c78b8") + Item(Rect, 11, 0, 1400, 1000, 600, "#d07828") + Item(Rect, 12, 1500, 1400, 1000, 600, "#d07828") + Item(Rect, 13, 3000, 1400, 1000, 600, "#d07828")),
            ("cycle", Item(Oval, 20, 1500, 0, 900, 900, "#3c78b8") + Item(Oval, 21, 2600, 1100, 900, 900, "#d07828") + Item(Oval, 22, 400, 1100, 900, 900, "#409060")),
            ("radial", Item(Oval, 30, 1600, 700, 700, 700, "#3c78b8") + Item(Oval, 31, 1600, 0, 600, 600, "#d07828") + Item(Oval, 32, 2700, 1400, 600, 600, "#d07828") + Item(Oval, 33, 600, 1400, 600, 600, "#d07828")),
            ("stacked", Item(Rect, 40, 1500, 0, 1000, 600, "#3c78b8") + Item(Rect, 41, 1000, 700, 2000, 600, "#d07828") + Item(Rect, 42, 500, 1400, 3000, 600, "#409060")),
            ("venn", Item(Oval, 50, 1300, 0, 1300, 1300, "#3c78b8") + Item(Oval, 51, 1900, 700, 1300, 1300, "#d07828") + Item(Oval, 52, 700, 700, 1300, 1300, "#409060")),
            ("bullseye", Item(Oval, 60, 1000, 0, 2000, 2000, "#409060") + Item(Oval, 61, 1350, 350, 1300, 1300, "#d07828") + Item(Oval, 62, 1700, 700, 600, 600, "#3c78b8")),
        ];
        var frames = new StringBuilder();
        var groups = new StringBuilder();
        for (int i = 0; i < diagrams.Length; i++)
        {
            (int x, int y) = (500000 + (i % 3 * 3900000), 800000 + (i / 3 * 2800000));
            _ = frames.Append(
                CultureInfo.InvariantCulture,
                $"<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"{10 + i}\" name=\"{diagrams[i].Kind}\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"{x}\" y=\"{y}\"/><a:ext cx=\"3400000\" cy=\"1700000\"/></p:xfrm>")
                .Append(
                    CultureInfo.InvariantCulture,
                    $"<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\"><com:legacyDrawing xmlns:com=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\" spid=\"_x0000_s{1026 + i}\"/></a:graphicData></a:graphic></p:graphicFrame>");
            _ = groups.Append(
                CultureInfo.InvariantCulture,
                $"<v:group id=\"_x0000_s{1026 + i}\" editas=\"{diagrams[i].Kind}\" style=\"position:absolute;left:{x / 12700}pt;top:{y / 12700}pt;width:268pt;height:134pt\" coordsize=\"4000,2000\">{diagrams[i].Content}</v:group>");
        }

        string drawing = $"<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\" xmlns:p=\"urn:schemas-microsoft-com:office:powerpoint\">{groups}</xml>";
        using var deck = Presentation.Create();
        _ = AddSlide(deck);
        return ObjectDecks.Load(ObjectDecks.WithShapes(
            ObjectDecks.Save(deck),
            frames.ToString(),
            ObjectDecks.Relationship("rIdVml", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing", "../drawings/vmlDrawing1.vml"),
            ("ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing))));

        static string Item(string format, int id, int left, int top, int width, int height, string color)
        {
            return string.Format(CultureInfo.InvariantCulture, format, id, left, top, width, height, color);
        }
    }

    // Each effect as a wide wave, which shows much of its texture, and as a thin one.
    private static Presentation CreateInkEffects(bool withEffects)
    {
        var deck = Presentation.Create();
        Slide slide = AddSlide(deck);
        InkEffect[] effects = [.. Enum.GetValues<InkEffect>().Where(static effect => effect is not (InkEffect.None or InkEffect.Unknown))];
        for (int i = 0; i < effects.Length; i++)
        {
            double x = 30 + (i % 4 * 232);
            double y = 40 + (i / 4 * 250);
            AddLabel(slide, x, y - 22, 200, effects[i].ToString());
            foreach ((string size, double width, double below) in new[] { ("wide", 28.0, 0.0), ("thin", 6.0, 120.0) })
            {
                InkPen brush = new(null, Blue, Length.FromPoints(width), Length.FromPoints(width), InkTip.Ellipse, Ratio.Zero, false, true, false, true, withEffects ? effects[i] : InkEffect.None, null);
                InkPoint[] points = [.. Enumerable.Range(0, 41).Select(step => new InkPoint(Length.FromPoints(x + 14 + (step * 4.4)), Length.FromPoints(y + below + 45 + (24 * Math.Sin(step / 5.0))), null, null))];
                slide.Shapes.Shapes.AddInk([new InkStroke(null, brush, points, null, null)]).Name = $"{effects[i]} {size}";
            }
        }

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
